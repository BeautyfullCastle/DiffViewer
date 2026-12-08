using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using DiffViewer.Services;
using DiffViewer.ViewModels;
using DiffViewer.Views;
using FluentAssertions;
using Xunit;

namespace DiffViewer.Tests.Views;

public class NewDiffDialogThemeTests
{
    [WpfFact]
    public void RefPickersUseTheSameThemeAsTheWorktreeButton()
    {
        var validator = new DiffLaunchValidator(new ProcessCommandLineEnvironment());
        var vm = new NewDiffDialogViewModel(DiffModeRegistry.BuildDefault(), validator,
            new LibGit2GitRefEnumerator(), new LibGit2GitWorktreeEnumerator(), new NullRecentContextsService());
        var dialog = new NewDiffDialog(vm);
        try
        {
            var key = new DataTemplateKey(typeof(BranchVsMergeBaseFormViewModel));
            var template = (DataTemplate)dialog.Resources[key];
            var form = (FrameworkElement)template.LoadContent();
            foreach (var theme in new[] { "Dark", "Light" })
            {
                form.Resources.MergedDictionaries.Clear();
                form.Resources.MergedDictionaries.Add((ResourceDictionary)Application.LoadComponent(
                    new Uri($"/DiffViewer;component/Resources/Themes/{theme}.xaml", UriKind.Relative)));
                form.Measure(new Size(600, 400));
                form.Arrange(new Rect(form.DesiredSize));
                form.UpdateLayout();

                var buttons = FindToggles(form).ToArray();
                var worktree = buttons.Single(button => button.Name == "WorktreeToggle");
                var pickers = buttons.Where(button => Equals(button.Content, "Pick…")).ToArray();
                pickers.Should().HaveCount(2);
                foreach (var picker in pickers)
                {
                    picker.Template.Should().BeSameAs(worktree.Template);
                    picker.Background.Should().Be(worktree.Background);
                    picker.Foreground.Should().Be(worktree.Foreground);
                }
            }
        }
        finally { dialog.Close(); }
    }

    private static IEnumerable<ToggleButton> FindToggles(DependencyObject parent)
    {
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            if (child is ToggleButton button) yield return button;
            foreach (var descendant in FindToggles(child)) yield return descendant;
        }
    }
}
