using System.Linq;
using DiffViewer.Services;
using FluentAssertions;
using LibGit2Sharp;
using Xunit;

namespace DiffViewer.Tests.Services;

public sealed class GitComparisonCatalogTests
{
    [Fact]
    public void Enumerate_EmptyRepositoryIsNotReportedAsAnError()
    {
        using var temp = new TempRepo();

        var result = new LibGit2GitComparisonCatalog().Enumerate(temp.Path);

        result.ErrorMessage.Should().BeNull();
        result.LocalBranches.Should().BeEmpty();
    }

    [Fact]
    public void Enumerate_NonRepositoryReturnsAnError()
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "diffviewer-catalog-" + System.Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(path);
        try
        {
            var result = new LibGit2GitComparisonCatalog().Enumerate(path);
            result.ErrorMessage.Should().NotBeNullOrWhiteSpace();
        }
        finally
        {
            System.IO.Directory.Delete(path, recursive: true);
        }
    }

    [Fact]
    public void Enumerate_ReturnsCheckoutStateAndSharesRefRows()
    {
        using var temp = new TempRepo();
        temp.WriteFile("file.txt", "first\n");
        var commit = temp.InitialCommit("first");
        temp.CreateBranch("feature/topic", commit);
        temp.CreateRemoteTrackingBranch("origin", "main", commit);

        var result = new LibGit2GitComparisonCatalog().Enumerate(temp.Path);

        result.IsBare.Should().BeFalse();
        result.IsDetachedHead.Should().BeFalse();
        result.CurrentBranchFriendlyName.Should().Be("master");
        result.CurrentHeadSha.Should().Be(commit.Sha);
        result.LocalBranches.Should().Contain(branch => branch.FriendlyName == "feature/topic");
        result.RemoteBranches.Should().Contain(branch => branch.FriendlyName == "origin/main");
    }

    [Fact]
    public void EnumerateHistory_PagesInStableOrderAndUsesCommitterTime()
    {
        using var temp = new TempRepo();
        temp.WriteFile("file.txt", "first\n");
        var first = temp.InitialCommit("first");
        temp.WriteFile("file.txt", "second\n");
        var second = temp.Commit("second");
        temp.WriteFile("file.txt", "third\n");
        var third = temp.Commit("third");
        var catalog = new LibGit2GitComparisonCatalog();

        var pageOne = catalog.EnumerateHistory(temp.Path, third.Sha, null, 2);
        var pageTwo = catalog.EnumerateHistory(temp.Path, third.Sha, pageOne[^1].Sha, 2);

        pageOne.Select(commit => commit.Sha).Should().ContainInOrder(third.Sha, second.Sha);
        pageTwo.Select(commit => commit.Sha).Should().ContainSingle().Which.Should().Be(first.Sha);
        pageOne[0].CommittedAt.Should().Be(DateTimeOffset.FromUnixTimeSeconds(temp.Author.When.ToUnixTimeSeconds()));
    }

    [Fact]
    public void Enumerate_StashesExposeTheirImmutableCommitSha()
    {
        using var temp = new TempRepo();
        temp.WriteFile("file.txt", "first\n");
        temp.InitialCommit();
        temp.WriteFile("file.txt", "modified\n");
        var stashCommit = temp.Stash("keep this snapshot");

        var result = new LibGit2GitComparisonCatalog().Enumerate(temp.Path);

        result.Stashes.Should().ContainSingle();
        result.Stashes[0].SymbolicName.Should().Be("stash@{0}");
        result.Stashes[0].TipSha.Should().Be(stashCommit.Sha);
    }
}
