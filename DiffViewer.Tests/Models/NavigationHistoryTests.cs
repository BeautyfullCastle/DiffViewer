using DiffViewer.Models;
using FluentAssertions;
using Xunit;

namespace DiffViewer.Tests;

public class NavigationHistoryTests
{
    [Fact]
    public void Record_NewPosition_CreatesBackEntryAndDropsForwardEntries()
    {
        var history = new NavigationHistory();
        history.Record(Entry("one.cs"));
        history.Record(Entry("two.cs"));
        history.MoveBack();

        history.Record(Entry("three.cs"));

        history.Current!.FilePath.Should().Be("three.cs");
        history.CanGoBack.Should().BeTrue();
        history.CanGoForward.Should().BeFalse();
    }

    [Fact]
    public void UpdateCurrentHunk_DoesNotCreateNavigationEntry()
    {
        var history = new NavigationHistory();
        history.Record(Entry("one.cs"));
        history.UpdateCurrentHunk(2);

        history.Record(Entry("two.cs"));
        history.PeekBack()!.HunkIndex.Should().Be(2);
        history.CanGoBack.Should().BeTrue();
    }

    [Fact]
    public void Record_SamePosition_UpdatesHunkWithoutAddingEntry()
    {
        var history = new NavigationHistory();
        history.Record(Entry("one.cs", 0));
        history.Record(Entry("one.cs", 3));

        history.CanGoBack.Should().BeFalse();
        history.Current!.HunkIndex.Should().Be(3);
    }

    [Fact]
    public void MoveBackAndForward_RestoreRecordedPositions()
    {
        var history = new NavigationHistory();
        history.Record(Entry("one.cs"));
        history.Record(Entry("two.cs"));

        history.MoveBack();
        history.Current!.FilePath.Should().Be("one.cs");
        history.CanGoForward.Should().BeTrue();

        history.MoveForward();
        history.Current!.FilePath.Should().Be("two.cs");
        history.CanGoForward.Should().BeFalse();
    }

    private static NavigationHistoryEntry Entry(string path, int hunk = -1) =>
        new(new ParsedCommandLine("C:\\repo", new DiffSide.WorkingTree(), new DiffSide.CommitIsh("HEAD")),
            path, WorkingTreeLayer.Unstaged, hunk);
}
