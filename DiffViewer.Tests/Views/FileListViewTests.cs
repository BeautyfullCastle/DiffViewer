using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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

public class FileListViewTests
{
    [WpfFact]
    public async Task DirectoryMenu_TargetsTheClickedFolderWithoutChangingTheSelectedFile()
    {
        using var repository = new TempRepo();
        using var main = new MainViewModel(new RepositoryService(repository.Path),
            new DiffSide.WorkingTree(), new DiffSide.CommitIsh("HEAD"));
        var copied = new List<string>();
        main.ClipboardWriter = copied.Add;

        var model = new FileListViewModel { DisplayMode = FileListDisplayMode.GroupedByDirectory };
        model.LoadFromChanges([Change("src/top.cs"), Change("src/nested/deep/leaf.cs")],
            repository.Path, isCommitVsCommit: false);
        var selected = model.FlatEntries.First(entry => entry.FileName == "top.cs");
        model.SelectedEntry = selected;
        var view = new FileListView { DataContext = model };
        var window = new Window
        {
            Width = 480, Height = 600, Content = view, DataContext = main,
            ShowActivated = false, ShowInTaskbar = false, Opacity = 0,
        };
        try
        {
            window.Show();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            foreach (var path in new[] { "src", @"src\nested\deep" })
            {
                var header = Descendants<TextBlock>(view).Single(block =>
                    block.DataContext is DirectoryNodeViewModel folder && folder.RepoRelativePath == path);
                header.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Right)
                {
                    RoutedEvent = Mouse.PreviewMouseDownEvent,
                    Source = header,
                });

                var menu = header.ContextMenu!;
                menu.PlacementTarget = header;
                menu.IsOpen = true;
                try
                {
                    var items = menu.Items.OfType<MenuItem>().ToDictionary(item => (string)item.Header);
                    items["Open in Explorer"].Command.Should().BeSameAs(main.OpenFolderInExplorerCommand);
                    items["Refresh"].Command.Should().BeSameAs(main.RefreshListCommand);
                    items.Should().NotContainKey("Copy file name");
                    copied.Clear();
                    foreach (var label in new[] { "Copy folder name", "Copy repo-relative path", "Copy full path" })
                    {
                        var item = items[label];
                        item.Command.Execute(item.CommandParameter);
                    }
                    copied.Should().Equal(Path.GetFileName(path), path, Path.Combine(main.RepoPath, path));
                    model.SelectedEntry.Should().BeSameAs(selected);
                    selected.IsSelected.Should().BeTrue();
                }
                finally
                {
                    menu.IsOpen = false;
                }
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            }

            var file = Descendants<Grid>(view).Single(grid => grid.DataContext == selected && grid.ContextMenu != null);
            file.ContextMenu.Items.OfType<MenuItem>().Select(item => item.Header)
                .Should().Contain("Copy file name").And.NotContain("Copy folder name");
        }
        finally
        {
            window.Close();
        }
    }

    [WpfTheory]
    [InlineData(FileListDisplayMode.GroupedByDirectory)]
    [InlineData(FileListDisplayMode.RepoRelative)]
    [InlineData(FileListDisplayMode.FullPath)]
    public async Task LargeList_VirtualizesRowsAndFollowsSelectionAcrossFiltersAndRefresh(FileListDisplayMode mode)
    {
        var changes = Enumerable.Range(0, 1500)
            .Select(index => Change($"src/module{index / 5:000}/ui/item{index:0000}.cs"))
            .ToArray();
        var model = new FileListViewModel { DisplayMode = mode };
        var view = new FileListView { DataContext = model };
        var window = new Window
        {
            Width = 480, Height = 600, Content = view,
            ShowActivated = false, ShowInTaskbar = false, Opacity = 0,
        };
        try
        {
            window.Show();
            model.LoadFromChanges(changes, @"C:\repo", isCommitVsCommit: false);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var rows = Descendants<TreeViewItem>(view).ToArray();
            rows.Should().Contain(row => row.DataContext == model.FlatEntries[0]);
            rows.Length.Should().BeLessThan(changes.Length / 2);

            model.SelectedEntry = model.FlatEntries[^1];
            await ExpectVisibleSelection(model.FlatEntries[^1]);
            model.SelectedEntry = model.FlatEntries[0];
            await ExpectVisibleSelection(model.FlatEntries[0]);

            model.FilterText = "item1499";
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var files = Descendants<TreeViewItem>(view).Select(row => row.DataContext).OfType<FileEntryViewModel>();
            files.Should().ContainSingle().Which.Should().BeSameAs(model.FlatEntries[^1]);

            model.FilterText = "";
            model.SelectedEntry = model.FlatEntries[^1];
            await ExpectVisibleSelection(model.FlatEntries[^1]);
            model.DisplayMode = mode == FileListDisplayMode.GroupedByDirectory
                ? FileListDisplayMode.RepoRelative : FileListDisplayMode.GroupedByDirectory;
            await ExpectVisibleSelection(model.FlatEntries[^1]);
            model.LoadFromChanges(changes, @"C:\repo", isCommitVsCommit: false);
            await ExpectVisibleSelection(model.FlatEntries[^1]);
        }
        finally
        {
            window.Close();
        }

        async Task ExpectVisibleSelection(FileEntryViewModel expected)
        {
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            model.SelectedEntry.Should().BeSameAs(expected);
            var selected = Descendants<TreeViewItem>(view).Single(row => row.IsSelected);
            selected.DataContext.Should().BeSameAs(expected);
            var tree = Descendants<TreeView>(view).Single();
            var top = selected.TranslatePoint(new Point(), tree).Y;
            top.Should().BeInRange(-1, tree.ActualHeight - selected.ActualHeight + 1);
        }
    }

    private static FileChange Change(string path) => new(
        path, null, FileStatus.Modified, null, WorkingTreeLayer.Unstaged, null, null,
        false, null, null, false, false, 0, 0);

    private static IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) yield return match;
            foreach (var descendant in Descendants<T>(child)) yield return descendant;
        }
    }
}
