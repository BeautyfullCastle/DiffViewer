using System.Globalization;
using System.IO;
using DiffViewer.Models;
using DiffViewer.ViewModels;
using DiffViewer.Views;

namespace DiffViewer.Services;

internal sealed class WindowCommands(MainWindowCoordinator coordinator, ISettingsService settings)
{
    public async Task<object> ExecuteAsync(string[] args, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(args);
        ct.ThrowIfCancellationRequested();
        if (args.Length == 0)
            throw new ArgumentException("A window command is required.", nameof(args));

        var command = args[0].ToLowerInvariant();
        switch (command)
        {
            case "capture":
                RequireCount(args, 2);
                return WindowCapture.Save(System.Windows.Application.Current.MainWindow, args[1]);
            case "settings":
                return WindowSettingsCommand.Execute(args, settings, coordinator.Current as MainViewModel);
            case "update":
                return await AnswerUpdatePromptAsync(args);
            case "compare":
                return await CompareAsync(args, ct).ConfigureAwait(true);
            case "refs":
                RequireCount(args, 1);
                return await GetRefsAsync(RequireViewModel().RepoPath, ct);
            case "commits":
                if (args.Length is < 2 or > 3)
                    throw new ArgumentException("Usage: commits <branch-or-sha> [after-sha]");
                var historyRepo = RequireViewModel().RepoPath;
                return await Task.Run(() => new LibGit2GitComparisonCatalog().EnumerateHistory(
                    historyRepo, args[1], args.ElementAtOrDefault(2), ComparisonSidePickerViewModel.HistoryPageSize), ct);
            case "side":
                return await SetSideAsync(args, ct);
            case "back":
            case "forward":
                RequireCount(args, 1);
                var restored = command == "back" ? await coordinator.GoBackAsync(ct) : await coordinator.GoForwardAsync(ct);
                if (!restored) throw new InvalidOperationException($"Cannot go {command} in this window's history.");
                return GetStatus(coordinator.Current as MainViewModel);
            case "dialog":
                return ExecuteDialog(args);
            case "status":
                RequireCount(args, 1);
                return GetStatus(coordinator.Current as MainViewModel);
            case "files":
                RequireCount(args, 1);
                return GetFiles(RequireViewModel());
            case "filter":
                if (args.Length > 2)
                    throw new ArgumentException("Usage: filter [text]", nameof(args));
                var list = RequireViewModel().FileList;
                list.FilterText = args.Length == 2 ? args[1] : string.Empty;
                return new { filter = list.FilterText, visibleFiles = list.FlatEntries.Count(entry => entry.IsVisible) };
            case "select":
                return await SelectAsync(RequireViewModel(), args, ct).ConfigureAwait(true);
            case "next":
            case "previous":
                return await NavigateAsync(RequireViewModel(), command, args, ct).ConfigureAwait(true);
            case "refresh":
                RequireCount(args, 1);
                var vm = RequireViewModel();
                vm.RefreshCommand.Execute(null);
                await vm.DiffPane.LastLoadTask.WaitAsync(ct).ConfigureAwait(true);
                return GetStatus(vm);
            case "zoom":
                RequireCount(args, 2);
                return Zoom(RequireViewModel(), args[1]);
            case "view":
                RequireCount(args, 2);
                return SetView(RequireViewModel(), args[1]);
            case "theme":
                RequireCount(args, 2);
                return SetTheme(args[1]);
            default:
                throw new ArgumentException($"Unknown window command '{args[0]}'.", nameof(args));
        }
    }

    private MainViewModel RequireViewModel() => coordinator.Current as MainViewModel
        ?? throw new InvalidOperationException("No repository comparison is active.");

    private static async Task<object> AnswerUpdatePromptAsync(string[] args)
    {
        RequireCount(args, 2);
        var action = args[1].ToLowerInvariant();
        var prompt = System.Windows.Application.Current?.MainWindow?.OwnedWindows
            .OfType<UpdatePromptWindow>().FirstOrDefault(window => window.IsVisible);
        var notification = prompt?.DataContext as UpdateNotificationViewModel;
        if (action == "status")
            return new { promptOpen = prompt is not null, version = notification?.PendingVersion };
        if (action is not ("accept" or "later" or "skip"))
            throw new ArgumentException("Update action must be status, accept, later, or skip.", nameof(args));
        if (prompt is null || notification is null)
            throw new InvalidOperationException("No update prompt is open.");

        var version = notification.PendingVersion;
        prompt.Close();
        switch (action)
        {
            case "accept":
                await notification.UpdateNowCommand.ExecuteAsync(null);
                break;
            case "later":
                notification.LaterCommand.Execute(null);
                break;
            case "skip":
                notification.SkipVersionCommand.Execute(null);
                break;
        }
        return new { action, version, status = notification.StatusText };
    }

    private object GetStatus(MainViewModel? vm)
    {
        var selected = vm?.FileList.SelectedEntry;
        var hunk = vm?.DiffPane.CurrentHunkIndex ?? -1;
        return new
        {
            pid = Environment.ProcessId,
            repo = vm?.RepoPath,
            left = vm?.LeftSide.ToString(),
            right = vm?.RightSide.ToString(),
            selectedPath = selected?.RepoRelativePath,
            selectedLayer = selected?.Change.Layer.ToString(),
            selectedHunk = hunk < 0 ? (int?)null : hunk + 1,
            hunkCount = vm?.DiffPane.CurrentHunks.Count ?? 0,
            view = (vm?.DiffPane.IsSideBySide ?? settings.Current.IsSideBySide) ? "split" : "inline",
            theme = settings.Current.Theme.ToString().ToLowerInvariant(),
            fontSize = vm?.DiffPane.FontSize ?? settings.Current.FontSize,
            isLoading = vm?.DiffPane.IsLoading ?? false,
            canGoBack = coordinator.CanGoBack,
            canGoForward = coordinator.CanGoForward,
            fileCount = vm?.FileList.FlatEntries.Count ?? 0,
        };
    }

    private static object GetFiles(MainViewModel vm) => vm.FileList.FlatEntries
        .Select(entry => new
        {
            path = entry.RepoRelativePath,
            layer = entry.Change.Layer.ToString(),
            hasVisibleDifferences = entry.HasVisibleDifferences,
            isViewed = entry.IsViewed,
            isVisible = entry.IsVisible,
            isSelected = ReferenceEquals(entry, vm.FileList.SelectedEntry),
        })
        .ToArray();

    private async Task<object> SelectAsync(MainViewModel vm, string[] args, CancellationToken ct)
    {
        if (args.Length is < 2 or > 3)
            throw new ArgumentException("Usage: select <repo-relative path> [layer]", nameof(args));

        WorkingTreeLayer? layer = null;
        if (args.Length == 3)
        {
            if (!Enum.TryParse<WorkingTreeLayer>(args[2], true, out var parsedLayer) || !Enum.IsDefined(parsedLayer))
                throw new ArgumentException($"Unknown change layer '{args[2]}'.", nameof(args));
            layer = parsedLayer;
        }

        var requestedPath = args[1].Replace('/', Path.DirectorySeparatorChar);
        if (string.IsNullOrWhiteSpace(requestedPath))
            throw new ArgumentException("A repo-relative path is required.", nameof(args));

        var matches = vm.FileList.FlatEntries
            .Where(entry => string.Equals(entry.RepoRelativePath, requestedPath, StringComparison.OrdinalIgnoreCase)
                && (layer is null || entry.Change.Layer == layer))
            .ToArray();
        if (matches.Length == 0)
            throw new InvalidOperationException($"No changed file matches '{requestedPath}'.");
        if (matches.Length > 1)
        {
            var layers = string.Join(", ", matches.Select(entry => entry.Change.Layer).Distinct());
            throw new InvalidOperationException($"'{requestedPath}' appears in multiple layers: {layers}. Specify a layer.");
        }

        vm.FileList.SelectedEntry = matches[0];
        await vm.DiffPane.LastLoadTask.WaitAsync(ct).ConfigureAwait(true);
        return GetStatus(vm);
    }

    private async Task<object> NavigateAsync(MainViewModel vm, string direction, string[] args, CancellationToken ct)
    {
        if (args.Length > 2)
            throw new ArgumentException($"Usage: {direction} [change|file|section]", nameof(args));
        var movement = args.Length == 1 ? "change" : args[1].ToLowerInvariant();
        var forward = direction == "next";
        var command = (movement, forward) switch
        {
            ("change", true) => vm.NavigateNextChangeCommand,
            ("change", false) => vm.NavigatePreviousChangeCommand,
            ("file", true) => vm.NavigateNextFileCommand,
            ("file", false) => vm.NavigatePreviousFileCommand,
            ("section", true) => vm.NavigateNextSectionCommand,
            ("section", false) => vm.NavigatePreviousSectionCommand,
            _ => throw new ArgumentException($"Unknown navigation target '{movement}'.", nameof(args)),
        };
        await command.ExecuteAsync(null).WaitAsync(ct).ConfigureAwait(true);
        return GetStatus(vm);
    }

    private async Task<object> SetSideAsync(string[] args, CancellationToken ct)
    {
        RequireCount(args, 3);
        var isLeft = args[1].ToLowerInvariant() switch
        {
            "left" => true,
            "right" => false,
            _ => throw new ArgumentException("Usage: side left|right <commit-ish|WORKING>"),
        };
        var current = RequireViewModel();
        var reference = args[2];
        if (reference.StartsWith("stash@{", StringComparison.Ordinal) && reference.EndsWith('}'))
        {
            var catalog = await GetRefsAsync(current.RepoPath, ct);
            reference = catalog.Stashes.FirstOrDefault(stash => stash.SymbolicName == reference)?.TipSha
                ?? throw new ArgumentException($"Cannot find stash '{reference}'.");
        }
        DiffSide chosen = string.Equals(reference, "WORKING", StringComparison.OrdinalIgnoreCase)
            ? new DiffSide.WorkingTree() : new DiffSide.CommitIsh(reference);
        if (!await coordinator.SwitchSideAsync(current, isLeft, chosen, branch: null, ct))
            throw new InvalidOperationException("The comparison could not be loaded.");
        return GetStatus(RequireViewModel());
    }

    private static async Task<ComparisonCatalogResult> GetRefsAsync(string repo, CancellationToken ct)
    {
        var catalog = await Task.Run(() => new LibGit2GitComparisonCatalog().Enumerate(repo), ct);
        if (catalog.ErrorMessage is not null) throw new InvalidOperationException(catalog.ErrorMessage);
        return catalog;
    }

    private async Task<object> CompareAsync(string[] args, CancellationToken ct)
    {
        if (args.Length < 2)
            throw new ArgumentException("Usage: compare <local comparison arguments>", nameof(args));
        var plan = await Task.Run(() => CompositionRoot.BuildArgs(args[1..]), ct).ConfigureAwait(true);
        if (plan.IsError)
            throw new ArgumentException(plan.Error?.Message ?? "Invalid local comparison arguments.", nameof(args));
        if (plan.IsPullRequest || plan.Local is null)
            throw new ArgumentException("The compare command accepts local comparison arguments only.", nameof(args));

        var switched = await coordinator.SwitchContextAsync(plan.Local, ct, showFailureDialog: false)
            .ConfigureAwait(true);
        if (!switched)
            throw new InvalidOperationException("The requested comparison could not be loaded.");
        return GetStatus(RequireViewModel());
    }

    private object ExecuteDialog(string[] args)
    {
        RequireCount(args, 2);
        var action = args[1].ToLowerInvariant();
        var dispatcher = System.Windows.Application.Current?.Dispatcher
            ?? throw new InvalidOperationException("The application dispatcher is unavailable.");
        var mainWindow = System.Windows.Application.Current.MainWindow;
        var ownedDialog = mainWindow.OwnedWindows.Cast<System.Windows.Window>().LastOrDefault(window => window.IsVisible);
        if (action != "close" && ownedDialog is not null)
            throw new InvalidOperationException($"Close the open {ownedDialog.Title} dialog first.");

        switch (action)
        {
            case "left":
            case "right":
                ((MainWindow)mainWindow).ShowSidePicker(action == "left");
                return new { opened = action };
            case "settings":
                var showSettings = RequireViewModel().ShowSettingsCommand;
                dispatcher.BeginInvoke(new Action(() => showSettings.Execute(null)));
                return new { scheduled = "settings" };
            case "shortcuts":
                var showShortcuts = RequireViewModel().ShowKeyboardShortcutsCommand;
                dispatcher.BeginInvoke(new Action(() => showShortcuts.Execute(null)));
                return new { scheduled = "shortcuts" };
            case "new":
                var recents = coordinator.Current switch
                {
                    MainViewModel active => active.Recents,
                    EmptyContextViewModel empty => empty.Recents,
                    _ => null,
                };
                if (recents is null || !recents.NewDiffCommand.CanExecute(null))
                    throw new InvalidOperationException("The new comparison dialog is unavailable.");
                dispatcher.BeginInvoke(new Action(() => _ = recents.NewDiffCommand.ExecuteAsync(null)));
                return new { scheduled = "new" };
            case "close":
                if (ownedDialog is null && mainWindow is MainWindow { OpenSidePicker: { } picker })
                {
                    picker.IsPickerOpen = false;
                    return new { closed = picker.SideLabel };
                }
                if (ownedDialog is null)
                    throw new InvalidOperationException("No owned dialog is open.");
                ownedDialog.Close();
                return new { closed = ownedDialog.GetType().Name };
            default:
                throw new ArgumentException("Dialog action must be left, right, settings, new, shortcuts, or close.", nameof(args));
        }
    }

    private static object Zoom(MainViewModel vm, string value)
    {
        switch (value.ToLowerInvariant())
        {
            case "in":
                vm.DiffPane.ZoomInCommand.Execute(null);
                break;
            case "out":
                vm.DiffPane.ZoomOutCommand.Execute(null);
                break;
            case "reset":
                vm.DiffPane.ZoomResetCommand.Execute(null);
                break;
            default:
                if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var size)
                    || !double.IsFinite(size))
                    throw new ArgumentException("Zoom must be in, out, reset, or a numeric font size.", nameof(value));
                vm.DiffPane.FontSize = size;
                break;
        }
        return new { fontSize = vm.DiffPane.FontSize };
    }

    private static object SetView(MainViewModel vm, string value)
    {
        vm.DiffPane.IsSideBySide = value.ToLowerInvariant() switch
        {
            "split" => true,
            "inline" => false,
            _ => throw new ArgumentException("View must be split or inline.", nameof(value)),
        };
        return new { view = vm.DiffPane.IsSideBySide ? "split" : "inline" };
    }

    private object SetTheme(string value)
    {
        var theme = value.ToLowerInvariant() switch
        {
            "light" => AppTheme.Light,
            "dark" => AppTheme.Dark,
            _ => throw new ArgumentException("Theme must be light or dark.", nameof(value)),
        };
        settings.Update(current => current with { Theme = theme });
        return new { theme = theme.ToString().ToLowerInvariant() };
    }

    private static void RequireCount(string[] args, int count)
    {
        if (args.Length != count)
            throw new ArgumentException("Unexpected arguments for this command.", nameof(args));
    }
}
