using System.Windows;
using DiffViewer.Rendering;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Rendering;
using AppTheme = DiffViewer.Models.AppTheme;

namespace DiffViewer.Views;

/// <summary>
/// AvalonEdit host that selects a readable syntax colorizer for the current
/// application theme without changing shared highlighting definitions.
/// </summary>
public sealed class ThemeAwareTextEditor : TextEditor
{
    public ThemeAwareTextEditor()
    {
        TextArea.SetResourceReference(TextArea.SelectionBrushProperty, "EditorSelectionBrush");
    }

    public static readonly DependencyProperty AppThemeProperty = DependencyProperty.Register(
        nameof(AppTheme),
        typeof(AppTheme),
        typeof(ThemeAwareTextEditor),
        new FrameworkPropertyMetadata(AppTheme.Light, OnAppThemeChanged));

    public AppTheme AppTheme
    {
        get => (AppTheme)GetValue(AppThemeProperty);
        set => SetValue(AppThemeProperty, value);
    }

    protected override IVisualLineTransformer CreateColorizer(IHighlightingDefinition highlightingDefinition) =>
        AppTheme == AppTheme.Dark
            ? new DarkSyntaxColorizer(highlightingDefinition)
            : base.CreateColorizer(highlightingDefinition);

    private static void OnAppThemeChanged(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs e)
    {
        var editor = (ThemeAwareTextEditor)dependencyObject;
        if (editor.SyntaxHighlighting is not { } highlightingDefinition) return;

        editor.SyntaxHighlighting = null;
        editor.SyntaxHighlighting = highlightingDefinition;
    }
}
