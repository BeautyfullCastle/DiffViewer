using DiffViewer.Models;
using DiffViewer.Services;
using DiffViewer.Tests.Services;
using DiffViewer.ViewModels;
using FluentAssertions;
using Xunit;

namespace DiffViewer.Tests.ViewModels;

public class ComparisonRefreshTests
{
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
