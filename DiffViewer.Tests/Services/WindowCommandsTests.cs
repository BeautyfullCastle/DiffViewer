using System.IO;
using System.Text.Json;
using DiffViewer.Models;
using DiffViewer.Services;
using DiffViewer.ViewModels;
using DiffViewer.Utility;
using FluentAssertions;
using Xunit;

namespace DiffViewer.Tests.Services;

public sealed class WindowCommandsTests : IDisposable
{
    private readonly string _settingsDirectory = Path.Combine(
        Path.GetTempPath(), "DiffViewer.WindowCommandsTests", Guid.NewGuid().ToString("N"));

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
