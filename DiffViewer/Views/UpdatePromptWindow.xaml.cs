using System.Windows;

namespace DiffViewer.Views;

public partial class UpdatePromptWindow : Window
{
    public UpdatePromptWindow()
    {
        InitializeComponent();
    }

    private void OnChoiceClick(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }
}
