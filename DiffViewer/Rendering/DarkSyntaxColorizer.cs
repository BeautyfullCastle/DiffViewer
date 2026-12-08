using System.Collections.Concurrent;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Rendering;

namespace DiffViewer.Rendering;

/// <summary>
/// Applies AvalonEdit syntax colors with enough brightness for a dark editor
/// surface. It reads the definition's colors at render time and does not
/// change shared highlighting definitions.
/// </summary>
internal sealed class DarkSyntaxColorizer : HighlightingColorizer
{
    private static readonly ConcurrentDictionary<Color, Brush> _brushes = new();

    public DarkSyntaxColorizer(IHighlightingDefinition definition) : base(definition)
    {
    }

    protected override void ApplyColorToElement(VisualLineElement element, HighlightingColor color)
    {
        base.ApplyColorToElement(element, color);

        if (element.TextRunProperties.ForegroundBrush is not SolidColorBrush foreground)
            return;

        Color adapted = AdaptColor(foreground.Color);
        if (adapted != foreground.Color)
            element.TextRunProperties.SetForegroundBrush(_brushes.GetOrAdd(adapted, CreateBrush));
    }

    private static Color AdaptColor(Color color)
    {
        double brightness = 0.2126 * color.R + 0.7152 * color.G + 0.0722 * color.B;
        if (brightness >= 150) return color;

        const double lift = 0.62;
        return Color.FromArgb(
            color.A,
            Lift(color.R, lift),
            Lift(color.G, lift),
            Lift(color.B, lift));
    }

    private static byte Lift(byte channel, double amount) =>
        (byte)Math.Round(channel + (255 - channel) * amount);

    private static Brush CreateBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
