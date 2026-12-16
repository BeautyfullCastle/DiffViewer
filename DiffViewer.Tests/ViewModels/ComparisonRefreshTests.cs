using DiffViewer.Models;
using DiffViewer.Services;
using DiffViewer.Tests.Services;
using DiffViewer.ViewModels;
using FluentAssertions;
using Xunit;

namespace DiffViewer.Tests.ViewModels;

public class ComparisonRefreshTests
{
    [Fact]
    public async Task MissingRepository_RefreshKeepsTheLastComparison()
    {
        using var repository = new TempRepo();
        repository.WriteFile("src/file.txt", "initial");
        repository.InitialCommit();
        repository.WriteFile("src/file.txt", "changed");
        using var main = new MainViewModel(new RepositoryService(repository.Path),
            new DiffSide.CommitIsh("HEAD"), new DiffSide.WorkingTree());
        main.RefreshCommand.Execute(null);
        await main.DiffPane.LastLoadTask;
        var entry = main.FileList.FlatEntries.Should().ContainSingle().Which;
        var messages = new List<string>();
        main.ToastHandler = messages.Add;

        TempRepo.DeleteDirectory(repository.Path);
        System.IO.Directory.Exists(repository.Path).Should().BeFalse();
        main.RefreshCommand.Execute(null);

        messages.Should().Equal("Could not reopen the repository.");
        main.FileList.FlatEntries.Should().ContainSingle().Which.Should().BeSameAs(entry);
    }

    [WpfFact]
    public async Task InitialLoadAndRefresh_EachBuildOneListAndKeepTheRequestedFile()
    {
        using var repository = new TempRepo();
        repository.WriteFile("src/a.cs", "a");
        repository.WriteFile("src/b.cs", "b");
        using var main = new MainViewModel(new RepositoryService(repository.Path),
            new DiffSide.CommitIsh("HEAD"), new DiffSide.WorkingTree(), initialFile: @"src\b.cs");
        int sectionsAdded = 0;
        main.FileList.Sections.CollectionChanged += (_, change) => sectionsAdded += change.NewItems?.Count ?? 0;

        await main.LoadInitialChangesAsync();
        await main.DiffPane.LastLoadTask;
        sectionsAdded.Should().Be(1);
        main.FileList.SelectedEntry?.FileName.Should().Be("b.cs");

        repository.WriteFile("src/c.cs", "c");
        main.RefreshCommand.Execute(null);
        await main.DiffPane.LastLoadTask;

        sectionsAdded.Should().Be(2);
        main.FileList.FlatEntries.Should().HaveCount(3);
        main.FileList.SelectedEntry?.FileName.Should().Be("b.cs");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MissingBranchAgainstWorkingTree_ReportsUnavailableSource(bool workingTreeOnLeft)
    {
        using var repository = new TempRepo();
        repository.WriteFile("file.txt", "initial");
        repository.InitialCommit();
        var missing = new DiffSide.CommitIsh("refs/heads/gone");
        var working = new DiffSide.WorkingTree();
        using var main = new MainViewModel(new RepositoryService(repository.Path),
            workingTreeOnLeft ? working : missing, workingTreeOnLeft ? missing : working);
        var messages = new List<string>();
        main.ToastHandler = messages.Add;

        main.RefreshCommand.Execute(null);

        messages.Should().Equal("Comparison source is no longer reachable.");
    }

    [Fact]
    public void UnbornHeadAgainstWorkingTree_RefreshesUntrackedFiles()
    {
        using var repository = new TempRepo();
        repository.WriteFile("new.txt", "new");
        using var main = new MainViewModel(new RepositoryService(repository.Path),
            new DiffSide.CommitIsh("HEAD"), new DiffSide.WorkingTree());

        main.RefreshCommand.Execute(null);

        main.FileList.FlatEntries.Should().ContainSingle().Which.FileName.Should().Be("new.txt");
    }
}
