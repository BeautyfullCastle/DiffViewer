using System;
using System.Collections.Generic;
using System.Linq;
using LibGit2Sharp;

namespace DiffViewer.Services;

/// <summary>
/// LibGit2Sharp-backed <see cref="IGitRefEnumerator"/>. Opens, reads,
/// closes — one short-lived <see cref="Repository"/> handle per call.
/// Safe to construct as an app-level singleton (no mutable state).
///
/// <para><b>Remote-tracking filter</b>: the synthetic
/// <c>origin/HEAD</c> symbolic ref is excluded from the remote-branch
/// list because it just mirrors whatever the picker already shows
/// under its real name (e.g. <c>origin/master</c>). Including it
/// would create a confusing duplicate row.</para>
///
/// <para><b>Tag handling</b>: both lightweight and annotated tags
/// are returned. <see cref="Tag.Target"/>.<see cref="GitObject.Peel{T}"/>
/// resolves annotated tags through their wrapper object to the
/// underlying commit. Tags that don't peel to a commit (e.g. tag of
/// a blob — rare) are dropped silently.</para>
/// </summary>
public sealed class LibGit2GitRefEnumerator : IGitRefEnumerator
{
    public RefEnumerationResult Enumerate(string canonicalRepoPath)
    {
        if (string.IsNullOrWhiteSpace(canonicalRepoPath)) return RefEnumerationResult.Empty;
        if (!Repository.IsValid(canonicalRepoPath)) return RefEnumerationResult.Empty;

        try
        {
            using var repo = new Repository(canonicalRepoPath);
            return Enumerate(repo);
        }
        catch (LibGit2SharpException)
        {
            return RefEnumerationResult.Empty;
        }
        catch (Exception)
        {
            return RefEnumerationResult.Empty;
        }
    }

    /// <summary>Enumerates refs and stashes on an already-open repository.</summary>
    internal static RefEnumerationResult Enumerate(Repository repo)
    {
        var local = repo.Branches
            .Where(branch => !branch.IsRemote && branch.Tip is not null)
            .Select(branch => new RefEntry(branch.FriendlyName, branch.Tip!.Sha, ShortSha(branch.Tip.Sha)))
            .OrderBy(entry => entry.FriendlyName, StringComparer.Ordinal)
            .ToArray();

        var remote = repo.Branches
            .Where(branch => branch.IsRemote
                && branch.Tip is not null
                && !branch.FriendlyName.EndsWith("/HEAD", StringComparison.Ordinal))
            .Select(branch => new RefEntry(branch.FriendlyName, branch.Tip!.Sha, ShortSha(branch.Tip.Sha)))
            .OrderBy(entry => entry.FriendlyName, StringComparer.Ordinal)
            .ToArray();

        var tags = repo.Tags
            .Select(tag => new
            {
                Name = tag.FriendlyName,
                Commit = tag.Target?.Peel<Commit>(),
            })
            .Where(item => item.Commit is not null)
            .Select(item => new RefEntry(item.Name, item.Commit!.Sha, ShortSha(item.Commit.Sha)))
            .OrderBy(entry => entry.FriendlyName, StringComparer.Ordinal)
            .ToArray();

        return new RefEnumerationResult(local, remote, tags, EnumerateStashes(repo));
    }

    public string? TryComputeMergeBase(string canonicalRepoPath, string refA, string refB)
    {
        if (string.IsNullOrWhiteSpace(canonicalRepoPath)) return null;
        if (string.IsNullOrWhiteSpace(refA)) return null;
        if (string.IsNullOrWhiteSpace(refB)) return null;
        if (!Repository.IsValid(canonicalRepoPath)) return null;

        try
        {
            using var repo = new Repository(canonicalRepoPath);
            var commitA = repo.Lookup<Commit>(refA);
            var commitB = repo.Lookup<Commit>(refB);
            if (commitA is null || commitB is null) return null;

            // FindMergeBase returns null when the two histories share no
            // common ancestor (orphaned branches). Surface that null so
            // the caller can render a "no common ancestor" hint instead
            // of a misleading "merge-base of X" SHA.
            return repo.ObjectDatabase.FindMergeBase(commitA, commitB)?.Sha;
        }
        catch (LibGit2SharpException)
        {
            return null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public string? TryGetDefaultRemoteBranch(string canonicalRepoPath)
    {
        if (string.IsNullOrWhiteSpace(canonicalRepoPath)) return null;
        if (!Repository.IsValid(canonicalRepoPath)) return null;

        try
        {
            using var repo = new Repository(canonicalRepoPath);
            // refs/remotes/origin/HEAD is the symbolic ref `git clone`
            // installs to record what the remote's HEAD was at clone
            // time. Not every clone has it (older Gits, manually
            // configured remotes, --no-tags variants) — in which case
            // we return null and let the caller leave the partner
            // field blank.
            var headRef = repo.Refs["refs/remotes/origin/HEAD"];
            if (headRef is not SymbolicReference symref) return null;

            var target = symref.Target;
            if (target is null) return null;

            const string remotePrefix = "refs/remotes/";
            var canonical = target.CanonicalName;
            if (string.IsNullOrEmpty(canonical)
                || !canonical.StartsWith(remotePrefix, StringComparison.Ordinal))
            {
                return null;
            }

            var friendly = canonical[remotePrefix.Length..];
            // Defensive: ignore an origin/HEAD that points back at itself
            // (would produce a nonsense recursive seed). Real-world this
            // doesn't happen — libgit2's git clone produces e.g.
            // refs/remotes/origin/HEAD -> refs/remotes/origin/main.
            if (friendly.Length == 0
                || friendly.EndsWith("/HEAD", StringComparison.Ordinal))
            {
                return null;
            }
            return friendly;
        }
        catch (LibGit2SharpException)
        {
            return null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string ShortSha(string sha) => sha.Length >= 7 ? sha[..7] : sha;

    /// <summary>
    /// Read <see cref="Repository.Stashes"/> into a list of
    /// <see cref="StashEntry"/> records, ordered most-recent-first
    /// (matching <c>git stash list</c>). Returns an empty list on any
    /// failure — stash enumeration should never break the picker.
    /// </summary>
    private static IReadOnlyList<StashEntry> EnumerateStashes(Repository repo)
    {
        try
        {
            var stashCollection = repo.Stashes;
            if (stashCollection is null) return Array.Empty<StashEntry>();

            var result = new List<StashEntry>();
            int index = 0;
            foreach (var stash in stashCollection)
            {
                var workTreeCommit = stash.WorkTree;
                if (workTreeCommit is null)
                {
                    index++;
                    continue;
                }

                result.Add(new StashEntry(
                    Index: index,
                    SymbolicName: $"stash@{{{index}}}",
                    Subject: stash.Message ?? string.Empty,
                    CreatedAt: workTreeCommit.Author?.When ?? default,
                    TipSha: workTreeCommit.Sha,
                    TipShortSha: ShortSha(workTreeCommit.Sha)));
                index++;
            }
            return result;
        }
        catch
        {
            return Array.Empty<StashEntry>();
        }
    }
}
