using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using DiffViewer.Models;
using DiffViewer.Services;
using DiffViewer.ViewModels;
using DiffViewer.Views;
using DiffViewer.Utility;
using FluentAssertions;
using Xunit;

namespace DiffViewer.Tests.Services;

public sealed class WindowCommandsTests : IDisposable
{
    private readonly string _settingsDirectory = Path.Combine(
        Path.GetTempPath(), "DiffViewer.WindowCommandsTests", Guid.NewGuid().ToString("N"));

    [WpfFact]
    public async Task UpdateCommands_RequireAnOpenOfferBeforeAcceptingIt()
    {
        var settings = CreateSettings("updates");
        var commands = new WindowCommands(CreateCoordinator(settings), settings);
        var status = JsonSerializer.SerializeToElement(
            await commands.ExecuteAsync(["update", "status"], CancellationToken.None));
        status.GetProperty("promptOpen").GetBoolean().Should().BeFalse();
        status.GetProperty("version").ValueKind.Should().Be(JsonValueKind.Null);
        var accept = () => commands.ExecuteAsync(["update", "accept"], CancellationToken.None);
        await accept.Should().ThrowAsync<InvalidOperationException>().WithMessage("No update prompt is open.");
    }

    [WpfFact]
    public async Task ExecuteAsync_ReportsAndChangesCurrentComparison()
    {
        using var repository = new TempRepo();
        repository.WriteFile("src/one.cs", "before\n");
        repository.InitialCommit();
        repository.WriteFile("src/one.cs", "after\n");
        var settings = CreateSettings("commands");

        var coordinator = CreateCoordinator(settings);
        await coordinator.StartFromParsedAsync(new ParsedCommandLine(
            repository.Path,
            new DiffSide.CommitIsh("HEAD"),
            new DiffSide.WorkingTree()));
        var vm = (MainViewModel)coordinator.Current!;
        await vm.DiffPane.LastLoadTask;
        var commands = new WindowCommands(coordinator, settings);

        await commands.ExecuteAsync(["select", "src/one.cs", "Unstaged"], CancellationToken.None);

        var status = JsonDocument.Parse(JsonSerializer.Serialize(
            await commands.ExecuteAsync(["status"], CancellationToken.None))).RootElement;
        status.GetProperty("pid").GetInt32().Should().Be(Environment.ProcessId);
        Path.TrimEndingDirectorySeparator(status.GetProperty("repo").GetString()!).Should().Be(repository.Path);
        status.GetProperty("selectedPath").GetString().Should().Be(Path.Combine("src", "one.cs"));
        status.GetProperty("left").GetString().Should().Be("HEAD");

        var files = JsonDocument.Parse(JsonSerializer.Serialize(
            await commands.ExecuteAsync(["files"], CancellationToken.None))).RootElement;
        files.GetArrayLength().Should().Be(1);
        files[0].GetProperty("path").GetString().Should().Be(Path.Combine("src", "one.cs"));
        files[0].GetProperty("layer").GetString().Should().Be("Unstaged");

        await commands.ExecuteAsync(["filter", "missing"], CancellationToken.None);
        vm.FileList.FlatEntries.Single().IsVisible.Should().BeFalse();
        await commands.ExecuteAsync(["filter"], CancellationToken.None);
        vm.FileList.FlatEntries.Single().IsVisible.Should().BeTrue();

        await commands.ExecuteAsync(["zoom", "in"], CancellationToken.None);
        vm.DiffPane.FontSize.Should().Be(12.0);
        settings.Current.FontSize.Should().Be(12.0);

        await commands.ExecuteAsync(["view", "inline"], CancellationToken.None);
        vm.DiffPane.IsSideBySide.Should().BeFalse();
        settings.Current.IsSideBySide.Should().BeFalse();

        await commands.ExecuteAsync(["theme", "dark"], CancellationToken.None);
        vm.DiffPane.AppTheme.Should().Be(AppTheme.Dark);
        settings.Current.Theme.Should().Be(AppTheme.Dark);

        await commands.ExecuteAsync(["refresh"], CancellationToken.None);
        await commands.ExecuteAsync(["next", "change"], CancellationToken.None);
        await commands.ExecuteAsync(["previous", "file"], CancellationToken.None);

        var compared = await commands.ExecuteAsync(
            ["compare", "--repo", repository.Path, "--left", "HEAD", "--right", "HEAD"],
            CancellationToken.None);
        compared.Should().NotBeNull();

        await coordinator.DisposeCurrentAsync();
    }

    [WpfFact]
    public async Task SideCommands_ListChoicesAndRestoreThePreviousSelection()
    {
        using var repository = new TempRepo();
        repository.WriteFile("one.txt", "first\n");
        var first = repository.InitialCommit();
        repository.CreateBranch("release", first);
        repository.WriteFile("one.txt", "second\n");
        repository.Commit("second");
        repository.WriteFile("one.txt", "local\n");
        var settings = CreateSettings("sides");
        var coordinator = CreateCoordinator(settings);
        var commands = new WindowCommands(coordinator, settings);
        async Task<JsonElement> Run(params string[] args) =>
            JsonSerializer.SerializeToElement(await commands.ExecuteAsync(args, CancellationToken.None));
        try
        {
            await coordinator.StartFromParsedAsync(new(repository.Path, new DiffSide.CommitIsh("HEAD"), new DiffSide.WorkingTree()));
            await Run("select", "one.txt");
            var refs = await Run("refs");
            refs.GetProperty("LocalBranches").EnumerateArray().Select(row => row.GetProperty("FriendlyName").GetString())
                .Should().Contain("release");
            (await Run("commits", "HEAD")).GetArrayLength().Should().Be(2);
            var changed = await Run("side", "right", "release");
            changed.GetProperty("left").GetString().Should().Be("HEAD");
            changed.GetProperty("right").GetString().Should().Be("release");
            var back = await Run("back");
            back.GetProperty("right").GetString().Should().Be("<working-tree>");
            back.GetProperty("selectedPath").GetString().Should().Be("one.txt");
            var invalid = () => Run("side", "left", "WORKING");
            await invalid.Should().ThrowAsync<ArgumentException>();
            (await Run("forward")).GetProperty("right").GetString().Should().Be("release");
        }
        finally { await coordinator.DisposeCurrentAsync(); }
    }

    [WpfFact]
    public async Task WorkingSideHeader_OpensCommitHistoryAndChangesOnlyThatSide()
    {
        using var repository = new TempRepo();
        repository.WriteFile("one.txt", "first\n");
        var commit = repository.InitialCommit();
        var coordinator = CreateCoordinator(CreateSettings("picker"));
        var right = new CommitMetadataHeaderRow { SideLabel = "Right", Side = new DiffSide.WorkingTree() };
        var window = new Window
        {
            Tag = coordinator, Content = right, Width = 400, Height = 120,
            Opacity = 0, ShowActivated = false, ShowInTaskbar = false,
        };
        try
        {
            await coordinator.StartFromParsedAsync(new(repository.Path, new DiffSide.CommitIsh("HEAD"), new DiffSide.WorkingTree()));
            window.Show();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var selector = (ToggleButton)right.FindName("Selector");
            ((IToggleProvider)new ToggleButtonAutomationPeer(selector).GetPattern(PatternInterface.Toggle)).Toggle();
            var popup = (Popup)right.FindName("PickerPopup");
            await WaitForAsync(() => popup.IsOpen && Descendants<Button>(popup.Child)
                .Any(button => button.CommandParameter is ComparisonCommitEntry && button.IsVisible));
            var row = Descendants<Button>(popup.Child).Single(button => button.CommandParameter is ComparisonCommitEntry && button.IsVisible);
            row.Command.Should().NotBeNull();
            ((IInvokeProvider)new ButtonAutomationPeer(row).GetPattern(PatternInterface.Invoke)).Invoke();
            await WaitForAsync(() => coordinator.Current is MainViewModel vm && vm.RightSide == new DiffSide.CommitIsh(commit.Sha));
            ((MainViewModel)coordinator.Current!).LeftSide.Should().Be(new DiffSide.CommitIsh("HEAD"));
            popup.IsOpen.Should().BeFalse();
        }
        finally
        {
            window.Close();
            await coordinator.DisposeCurrentAsync();
        }
    }

    private static async Task WaitForAsync(Func<bool> predicate)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!predicate()) await Task.Delay(15, timeout.Token);
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T match) yield return match;
            foreach (var descendant in Descendants<T>(child)) yield return descendant;
        }
    }

    [WpfFact]
    public async Task ExecuteAsync_InvalidAction_ThrowsArgumentException()
    {
        var settings = CreateSettings("bad-command");

        var coordinator = CreateCoordinator(settings);
        var commands = new WindowCommands(coordinator, settings);

        var act = () => commands.ExecuteAsync(["unknown"], CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentException>();
    }

    [WpfFact]
    public async Task Compare_WhenBuildFails_KeepsCurrentContextAndDoesNotOpenDialog()
    {
        using var repository = new TempRepo();
        repository.WriteFile("one.txt", "before\n");
        repository.InitialCommit();
        repository.WriteFile("one.txt", "after\n");
        var settings = CreateSettings("failed-compare");
        var dialog = new TestDialog();

        var coordinator = CreateCoordinator(settings, dialog, failSameSideComparison: true);
        await coordinator.StartFromParsedAsync(new ParsedCommandLine(
            repository.Path,
            new DiffSide.CommitIsh("HEAD"),
            new DiffSide.WorkingTree()));
        var original = coordinator.Current;
        var commands = new WindowCommands(coordinator, settings);

        var act = () => commands.ExecuteAsync(
            ["compare", "--repo", repository.Path, "--left", "HEAD", "--right", "HEAD"],
            CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("The requested comparison could not be loaded.");
        coordinator.Current.Should().BeSameAs(original);
        dialog.ConfirmRemoveCallCount.Should().Be(0);
        await coordinator.DisposeCurrentAsync();
    }

    private static MainWindowCoordinator CreateCoordinator(
        ISettingsService settings,
        TestDialog? dialog = null,
        bool failSameSideComparison = false)
    {
        var services = new AppServices(
            settings,
            new DiffService(),
            new ExternalAppLauncher(settings),
            new NullRecentContextsService(),
            new MainWindowCoordinatorTests.FakePullRequestResolver(),
            new MainWindowCoordinatorTests.FakeMissingClonePromptHost(),
            new MainWindowCoordinatorTests.FakeNewDiffDialogHost(),
            new MainWindowCoordinatorTests.StubGitHubClient(),
            new MainWindowCoordinatorTests.StubPullRequestLocalFetcher(),
            new MainWindowCoordinatorTests.StubWindowVisibilityProbe());

        return new MainWindowCoordinator(
            services,
            dialog ?? new TestDialog(),
            contextFactory: async (parsed, appServices, scope, ct, _) =>
            {
                if (failSameSideComparison && parsed.Left == parsed.Right)
                    throw new InvalidOperationException("Test context build failure.");
                var repository = new RepositoryService(parsed.RepoPath);
                scope.Register(repository);
                var vm = new MainViewModel(
                    repository,
                    parsed.Left,
                    parsed.Right,
                    appServices.DiffService,
                    settingsService: appServices.SettingsService,
                    scope: scope);
                await vm.LoadInitialChangesAsync(ct);
                await vm.DiffPane.LastLoadTask.WaitAsync(ct);
                return vm;
            });
    }

    private SettingsService CreateSettings(string name)
    {
        Directory.CreateDirectory(_settingsDirectory);
        return new SettingsService(Path.Combine(_settingsDirectory, $"{name}.json"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_settingsDirectory))
            Directory.Delete(_settingsDirectory, recursive: true);
    }

    private sealed class TestDialog : IDialogService
    {
        public int ConfirmRemoveCallCount { get; private set; }
        public void ShowError(string title, string message) { }
        public bool ConfirmRemoveStaleEntry(string repoPath, string error)
        {
            ConfirmRemoveCallCount++;
            return false;
        }
    }
}
