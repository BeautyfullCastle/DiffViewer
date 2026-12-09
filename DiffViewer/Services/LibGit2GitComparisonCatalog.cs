using System;
using System.Collections.Generic;
using System.Linq;
using LibGit2Sharp;

namespace DiffViewer.Services;

/// <summary>LibGit2Sharp implementation of <see cref="IGitComparisonCatalog"/>.</summary>
public sealed class LibGit2GitComparisonCatalog : IGitComparisonCatalog
{
    public ComparisonCatalogResult Enumerate(string canonicalRepoPath)
    {
        if (string.IsNullOrWhiteSpace(canonicalRepoPath))
        {
            return ComparisonCatalogResult.Unavailable("Repository path is empty.");
        }
        if (!Repository.IsValid(canonicalRepoPath))
        {
            return ComparisonCatalogResult.Unavailable("The path does not contain a Git repository.");
        }

        try
        {
            using var repo = new Repository(canonicalRepoPath);
            bool detached = !repo.Info.IsHeadUnborn && repo.Info.IsHeadDetached;
            string? currentBranch = !repo.Info.IsHeadUnborn && !detached
                ? repo.Head.FriendlyName
                : null;

            var refs = LibGit2GitRefEnumerator.Enumerate(repo);

            return new ComparisonCatalogResult(
                repo.Info.IsBare,
                detached,
                currentBranch,
                repo.Head.Tip?.Sha,
                refs.LocalBranches,
                refs.RemoteBranches,
                refs.Stashes);
        }
        catch (Exception ex)
        {
            return ComparisonCatalogResult.Unavailable(ex.Message);
        }
    }

    public IReadOnlyList<ComparisonCommitEntry> EnumerateHistory(
        string canonicalRepoPath,
        string anchorCommitIsh,
        string? beforeCommitSha,
        int pageSize)
    {
        if (string.IsNullOrWhiteSpace(canonicalRepoPath))
        {
            throw new ArgumentException("Repository path is empty.", nameof(canonicalRepoPath));
        }
        if (string.IsNullOrWhiteSpace(anchorCommitIsh))
        {
            throw new ArgumentException("History anchor is empty.", nameof(anchorCommitIsh));
        }
        if (pageSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(pageSize), "Page size must be positive.");
        }
        if (!Repository.IsValid(canonicalRepoPath))
        {
            throw new InvalidOperationException("The path does not contain a Git repository.");
        }

        using var repo = new Repository(canonicalRepoPath);
        var anchor = CommitIshResolver.PeelToCommit(repo, anchorCommitIsh);
        if (anchor is null)
        {
            throw new InvalidOperationException($"History anchor '{anchorCommitIsh}' does not resolve to a commit.");
        }

        var result = new List<ComparisonCommitEntry>(pageSize);
        bool afterCursor = string.IsNullOrWhiteSpace(beforeCommitSha);
        foreach (var commit in repo.Commits.QueryBy(new CommitFilter
        {
            IncludeReachableFrom = anchor,
            SortBy = CommitSortStrategies.Topological | CommitSortStrategies.Time,
        }))
        {
            if (!afterCursor)
            {
                if (string.Equals(commit.Sha, beforeCommitSha, StringComparison.OrdinalIgnoreCase))
                {
                    afterCursor = true;
                }
                continue;
            }

            result.Add(new ComparisonCommitEntry(
                commit.Sha,
                ShortSha(commit.Sha),
                commit.MessageShort ?? string.Empty,
                commit.Author?.Name ?? string.Empty,
                commit.Committer?.When ?? default));
            if (result.Count == pageSize) break;
        }

        if (!afterCursor) throw new ArgumentException($"Commit '{beforeCommitSha}' is outside this history.");
        return result;
    }

    private static string ShortSha(string sha) => sha.Length > 7 ? sha[..7] : sha;
}
