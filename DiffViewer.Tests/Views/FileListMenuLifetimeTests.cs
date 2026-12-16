using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DiffViewer.Models;
using DiffViewer.Services;
using DiffViewer.Tests.Services;
using DiffViewer.ViewModels;
using DiffViewer.Views;
using FluentAssertions;
using Xunit;

namespace DiffViewer.Tests.Views;

public class FileListMenuLifetimeTests
{
    [WpfTheory]
    [InlineData(FileListDisplayMode.GroupedByDirectory)]
    [InlineData(FileListDisplayMode.RepoRelative)]
    [InlineData(FileListDisplayMode.FullPath)]
    public async Task RecyclingAnOpenMenuTarget_ClosesTheMenu(FileListDisplayMode mode)
    {
        using var repository = new TempRepo();
        using var main = new MainViewModel(new RepositoryService(repository.Path),
            new DiffSide.CommitIsh("HEAD"), new DiffSide.WorkingTree());
        var list = main.FileList;
        list.DisplayMode = mode;
        var changes = Enumerable.Range(0, 1000).Select(index => new FileChange(
            $"src/{index / 5:000}/ui/item{index:0000}.txt", null, FileStatus.Modified, null,
            WorkingTreeLayer.Unstaged, null, null, false, null, null, false, false, 0, 0)).ToArray();
        list.LoadFromChanges(changes, repository.Path, isCommitVsCommit: false);
        var view = new FileListView { DataContext = list };
        var window = new Window
        {
            Width = 480, Height = 600, Content = view, DataContext = main,
            ShowActivated = false, ShowInTaskbar = false, Opacity = 0,
        };
        try
        {
            window.Show();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var target = MenuTargets(view).Single(row => list.IsGroupedMode
                ? row.DataContext is DirectoryNodeViewModel { RepoRelativePath: @"src\000\ui" }
                : row.DataContext == list.FlatEntries[1]);
            var menu = target.ContextMenu;
            menu.PlacementTarget = target;
            menu.IsOpen = true;
            try
            {
                menu.IsOpen.Should().BeTrue();
                foreach (int index in new[] { 899, 620 })
                {
                    list.SelectedEntry = list.FlatEntries[index];
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                }
                menu.IsOpen.Should().BeFalse();
            }
            finally { menu.IsOpen = false; }
        }
        finally { window.Close(); }
    }

    private static IEnumerable<FrameworkElement> MenuTargets(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is FrameworkElement { ContextMenu: not null } row) yield return row;
            foreach (var target in MenuTargets(child)) yield return target;
        }
    }
}
