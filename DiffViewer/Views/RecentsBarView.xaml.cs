using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace DiffViewer.Views;

public partial class RecentsBarView : UserControl
{
    public RecentsBarView()
    {
        InitializeComponent();
    }

    private void OnOpenRepositoryMenu(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        button.ContextMenu.PlacementTarget = button;
        button.ContextMenu.Placement = PlacementMode.Bottom;
        button.ContextMenu.IsOpen = true;
    }
}
