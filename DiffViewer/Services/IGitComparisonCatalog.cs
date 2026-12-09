using System;
using System.Collections.Generic;

namespace DiffViewer.Services;

/// <summary>Read-only repository choices for the comparison-side picker and CLI.</summary>
public interface IGitComparisonCatalog
{
    ComparisonCatalogResult Enumerate(string canonicalRepoPath);

    /// <summary>Returns a page of commits reachable from a branch name or commit SHA.</summary>
    IReadOnlyList<ComparisonCommitEntry> EnumerateHistory(
        string canonicalRepoPath,
        string anchorCommitIsh,
        string? beforeCommitSha,
        int pageSize);
}

public sealed record ComparisonCatalogResult(
    bool IsBare,
    bool IsDetachedHead,
    string? CurrentBranchFriendlyName,
    string? CurrentHeadSha,
    IReadOnlyList<RefEntry> LocalBranches,
    IReadOnlyList<RefEntry> RemoteBranches,
    IReadOnlyList<StashEntry> Stashes,
    string? ErrorMessage = null)
{
    public static ComparisonCatalogResult Empty { get; } = new(
        false, false, null, null,
        Array.Empty<RefEntry>(),
        Array.Empty<RefEntry>(),
        Array.Empty<StashEntry>());

    public static ComparisonCatalogResult Unavailable(string errorMessage) => new(
        false, false, null, null,
        Array.Empty<RefEntry>(),
        Array.Empty<RefEntry>(),
        Array.Empty<StashEntry>(),
        errorMessage);
}

public sealed record ComparisonCommitEntry(
    string Sha,
    string ShortSha,
    string Subject,
    string AuthorName,
    DateTimeOffset CommittedAt);
