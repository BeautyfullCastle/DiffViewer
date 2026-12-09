using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DiffViewer.Models;
using DiffViewer.Services;
using DiffViewer.ViewModels;

namespace DiffViewer.Views;

public partial class CommitMetadataHeaderRow : UserControl
{
    public static readonly DependencyProperty SideProperty =
        DependencyProperty.Register(nameof(Side), typeof(DiffSide), typeof(CommitMetadataHeaderRow));

    public DiffSide Side
    {
        get => (DiffSide)GetValue(SideProperty);
        set => SetValue(SideProperty, value);
    }

    public static readonly DependencyProperty SideLabelProperty =
        DependencyProperty.Register(nameof(SideLabel), typeof(string), typeof(CommitMetadataHeaderRow));

    public string SideLabel
    {
        get => (string)GetValue(SideLabelProperty);
        set => SetValue(SideLabelProperty, value);
    }

    public CommitMetadataHeaderRow() => InitializeComponent();

    internal bool IsPickerOpen
    {
        get => PickerPopup.IsOpen;
        set => Selector.IsChecked = value;
    }

    internal FrameworkElement PickerView => PickerContent;

    private async void OnPickerOpened(object sender, EventArgs e)
    {
        if (Window.GetWindow(this)?.Tag is not MainWindowCoordinator coordinator ||
            coordinator.Current is not MainViewModel current)
        {
            Selector.IsChecked = false;
            return;
        }

        var isLeft = SideLabel == "Left";
        var picker = new ComparisonSidePickerViewModel(new LibGit2GitComparisonCatalog(), current.RepoPath,
            Side, isLeft ? current.RightSide : current.LeftSide, coordinator.GetBrowseBranch(current, isLeft));
        PickerContent.DataContext = picker;
        picker.SideChosen += Choose;
        await picker.InitializeAsync();
        if (PickerPopup.IsOpen && ReferenceEquals(PickerContent.DataContext, picker))
            PickerContent.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));

        async void Choose(DiffSide chosen, string? branch)
        {
            if (!PickerPopup.IsOpen || !ReferenceEquals(PickerContent.DataContext, picker)) return;
            Selector.IsChecked = false;
            try
            {
                if (!await coordinator.SwitchSideAsync(current, isLeft, chosen, branch) &&
                    ReferenceEquals(coordinator.Current, current))
                    MessageBox.Show("The comparison could not be loaded.", "DiffViewer");
            }
            catch (ArgumentException error)
            {
                MessageBox.Show(error.Message, "DiffViewer");
            }
        }
    }

    private void OnPickerKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        Selector.IsChecked = false;
        Selector.Focus();
        e.Handled = true;
    }

    private void OnPickerClosed(object sender, EventArgs e) => PickerContent.DataContext = null;

    private void OnHeaderUnloaded(object sender, RoutedEventArgs e) => Selector.IsChecked = false;
}
