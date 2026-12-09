using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using DiffViewer.Models;
using DiffViewer.Services;
using DiffViewer.ViewModels;
using FluentAssertions;
using Xunit;

namespace DiffViewer.Tests.ViewModels;

public sealed class ComparisonSidePickerViewModelTests
{
    [Fact]
    public async Task InitializeAsync_BrowsesSelectedCommitWhenNoBranchWasRemembered()
    {
        var catalog = new FakeCatalog
        {
            Result = new ComparisonCatalogResult(
                IsBare: false,
                IsDetachedHead: true,
                CurrentBranchFriendlyName: null,
                CurrentHeadSha: "current-head",
                LocalBranches: new[] { new RefEntry("topic", "branch-tip", "branch-") },
                RemoteBranches: Array.Empty<RefEntry>(),
                Stashes: Array.Empty<StashEntry>()),
        };
        var sut = new ComparisonSidePickerViewModel(
            catalog,
            "repo",
            new DiffSide.CommitIsh("selected-sha"),
            new DiffSide.CommitIsh("other-sha"),
            rememberedBranch: null);

        await sut.InitializeAsync();

        catalog.HistoryAnchors.Should().ContainSingle().Which.Should().Be("selected-sha");
        sut.HistoryBranchName.Should().BeNull();
        sut.VisibleHistory.Should().ContainSingle();

        var checkout = sut.VisibleLocalBranches.Single(branch => branch.FriendlyName == "HEAD");
        await sut.BrowseBranchCommand.ExecuteAsync(checkout);
        sut.WorkingTreeAvailable.Should().BeTrue();
    }

    [Fact]
    public async Task BrowseBranch_LoadsItsPinnedTipAndMovesToCommitsTab()
    {
        var catalog = new FakeCatalog
        {
            Result = new ComparisonCatalogResult(
                IsBare: false,
                IsDetachedHead: false,
                CurrentBranchFriendlyName: "main",
                CurrentHeadSha: "main-tip",
                LocalBranches: new[]
                {
                    new RefEntry("main", "main-tip", "main-ti"),
                    new RefEntry("feature", "feature-tip", "feature"),
                },
                RemoteBranches: Array.Empty<RefEntry>(),
                Stashes: Array.Empty<StashEntry>()),
        };
        var sut = new ComparisonSidePickerViewModel(
            catalog,
            "repo",
            new DiffSide.WorkingTree(),
            new DiffSide.CommitIsh("main"),
            rememberedBranch: "main");
        await sut.InitializeAsync();
        sut.SelectedTabIndex = 1;

        await sut.BrowseBranchCommand.ExecuteAsync(catalog.Result.LocalBranches[1]);

        sut.SelectedTabIndex.Should().Be(0);
        sut.HistoryBranchName.Should().Be("feature");
        catalog.HistoryAnchors.Should().Contain("feature-tip");
        sut.VisibleHistory.Should().ContainSingle().Which.Sha.Should().Be("feature-tip");
        sut.WorkingTreeAvailable.Should().BeFalse();
    }

    [Fact]
    public async Task WorkingTree_RecognizesHeadButHidesForAnUnrelatedCommit()
    {
        var catalog = new FakeCatalog
        {
            Result = new ComparisonCatalogResult(
                false,
                false,
                "main",
                "main-tip",
                new[]
                {
                    new RefEntry("main", "main-tip", "main-ti"),
                    new RefEntry("feature", "feature-tip", "feature"),
                },
                Array.Empty<RefEntry>(),
                Array.Empty<StashEntry>()),
        };
        var headSide = new ComparisonSidePickerViewModel(
            catalog, "repo", new DiffSide.CommitIsh("HEAD"), new DiffSide.CommitIsh("base"), null);
        await headSide.InitializeAsync();
        headSide.WorkingTreeAvailable.Should().BeTrue();

        var unrelatedCommit = new ComparisonSidePickerViewModel(
            catalog, "repo", new DiffSide.CommitIsh("unrelated-sha"), new DiffSide.CommitIsh("base"), null);
        await unrelatedCommit.InitializeAsync();
        unrelatedCommit.WorkingTreeAvailable.Should().BeFalse();
    }

    [Fact]
    public async Task WorkingTree_IsAvailableForDetachedHeadOnlyWhenOtherSideIsACommit()
    {
        var detachedCatalog = new FakeCatalog
        {
            Result = new ComparisonCatalogResult(
                IsBare: false,
                IsDetachedHead: true,
                CurrentBranchFriendlyName: null,
                CurrentHeadSha: "head",
                LocalBranches: Array.Empty<RefEntry>(),
                RemoteBranches: Array.Empty<RefEntry>(),
                Stashes: Array.Empty<StashEntry>()),
        };
        var valid = new ComparisonSidePickerViewModel(
            detachedCatalog, "repo", new DiffSide.CommitIsh("head"), new DiffSide.CommitIsh("base"), null);
        await valid.InitializeAsync();
        valid.WorkingTreeAvailable.Should().BeTrue();

        var invalid = new ComparisonSidePickerViewModel(
            detachedCatalog, "repo", new DiffSide.CommitIsh("head"), new DiffSide.WorkingTree(), null);
        await invalid.InitializeAsync();
        invalid.WorkingTreeAvailable.Should().BeFalse();
    }

    [Fact]
    public async Task PickingStashReturnsItsImmutableSha()
    {
        var stash = new StashEntry(0, "stash@{0}", "saved", DateTimeOffset.UtcNow, "immutable-sha", "immutable");
        var catalog = new FakeCatalog
        {
            Result = new ComparisonCatalogResult(
                false, false, "main", "head", Array.Empty<RefEntry>(), Array.Empty<RefEntry>(), new[] { stash }),
        };
        var sut = new ComparisonSidePickerViewModel(
            catalog, "repo", new DiffSide.CommitIsh("head"), new DiffSide.CommitIsh("base"), null);
        DiffSide? chosen = null;
        sut.SideChosen += (side, _) => chosen = side;
        await sut.InitializeAsync();

        sut.PickStashCommand.Execute(stash);

        chosen.Should().Be(new DiffSide.CommitIsh("immutable-sha"));
    }

    private sealed class FakeCatalog : IGitComparisonCatalog
    {
        public ComparisonCatalogResult Result { get; init; } = ComparisonCatalogResult.Empty;
        public List<string> HistoryAnchors { get; } = new();

        public ComparisonCatalogResult Enumerate(string canonicalRepoPath) => Result;

        public IReadOnlyList<ComparisonCommitEntry> EnumerateHistory(
            string canonicalRepoPath,
            string anchorCommitIsh,
            string? beforeCommitSha,
            int pageSize)
        {
            HistoryAnchors.Add(anchorCommitIsh);
            return new[]
            {
                new ComparisonCommitEntry(anchorCommitIsh, anchorCommitIsh, "subject", "author", DateTimeOffset.UtcNow),
            };
        }
    }
}
