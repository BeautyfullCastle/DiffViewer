using System;
using System.Collections.Generic;

namespace DiffViewer.Models;

/// <summary>One comparison and file position in the window's navigation history.</summary>
internal sealed record NavigationHistoryEntry(
    ParsedCommandLine Comparison,
    string? FilePath,
    WorkingTreeLayer? Layer,
    int HunkIndex,
    IReviewRef? Review = null);

/// <summary>Bounded back/forward history for successful user navigation.</summary>
internal sealed class NavigationHistory
{
    private const int Capacity = 100;
    private readonly List<NavigationHistoryEntry> _entries = new();
    private int _index = -1;

    public bool CanGoBack => _index > 0;
    public bool CanGoForward => _index >= 0 && _index < _entries.Count - 1;
    public NavigationHistoryEntry? Current => _index < 0 ? null : _entries[_index];

    public void Record(NavigationHistoryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (Current is { } current && SamePosition(current, entry))
        {
            _entries[_index] = entry;
            return;
        }

        if (CanGoForward) _entries.RemoveRange(_index + 1, _entries.Count - _index - 1);
        _entries.Add(entry);
        _index = _entries.Count - 1;
        if (_entries.Count > Capacity)
        {
            _entries.RemoveAt(0);
            _index--;
        }
    }

    public NavigationHistoryEntry? PeekBack() => CanGoBack ? _entries[_index - 1] : null;
    public NavigationHistoryEntry? PeekForward() => CanGoForward ? _entries[_index + 1] : null;

    public bool IsBackDestination(NavigationHistoryEntry entry) => ReferenceEquals(PeekBack(), entry);
    public bool IsForwardDestination(NavigationHistoryEntry entry) => ReferenceEquals(PeekForward(), entry);

    public void MoveBack() { if (CanGoBack) _index--; }
    public void MoveForward() { if (CanGoForward) _index++; }

    public void UpdateCurrentHunk(int hunkIndex)
    {
        if (Current is { } current && current.HunkIndex != hunkIndex)
            _entries[_index] = current with { HunkIndex = hunkIndex };
    }

    public void ReplaceCurrent(NavigationHistoryEntry entry)
    {
        if (_index >= 0) _entries[_index] = entry;
        else Record(entry);
    }

    private static bool SamePosition(NavigationHistoryEntry left, NavigationHistoryEntry right) =>
        string.Equals(left.Comparison.RepoPath, right.Comparison.RepoPath, StringComparison.OrdinalIgnoreCase) &&
        left.Comparison.Left == right.Comparison.Left &&
        left.Comparison.Right == right.Comparison.Right &&
        Equals(left.Review, right.Review) &&
        string.Equals(left.FilePath, right.FilePath, StringComparison.OrdinalIgnoreCase) &&
        left.Layer == right.Layer;
}
