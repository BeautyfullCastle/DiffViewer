using System.Windows;
using System.Windows.Media;
using DiffViewer.Models;
using DiffViewer.Views;
using FluentAssertions;
using ICSharpCode.AvalonEdit.Highlighting;
using Xunit;

namespace DiffViewer.Tests.Rendering;

public class DarkSyntaxColorizerTests
{
    [StaFact]
    public void SwitchingTheme_RecolorsTokensAndRestoresOriginalSyntaxColors()
    {
        var editor = new ThemeAwareTextEditor
        {
            SyntaxHighlighting = HighlightingManager.Instance.GetDefinition("C#"),
            Text = "public class Example { } // comment",
        };
        var light = TokenColors(editor);
        editor.AppTheme = AppTheme.Dark;
        var dark = TokenColors(editor);

        dark.Distinct().Count().Should().BeGreaterThan(1);
        dark.Should().NotEqual(light);
        editor.AppTheme = AppTheme.Light;
        TokenColors(editor).Should().Equal(light);
    }

    private static Color[] TokenColors(ThemeAwareTextEditor editor)
    {
        var size = new Size(640, 120);
        editor.Measure(size);
        editor.Arrange(new Rect(size));
        editor.UpdateLayout();
        var view = editor.TextArea.TextView;
        var line = view.GetOrConstructVisualLine(editor.Document.GetLineByNumber(1));
        return line.Elements
            .Select(element => ((SolidColorBrush)element.TextRunProperties.ForegroundBrush).Color)
            .ToArray();
    }
}
