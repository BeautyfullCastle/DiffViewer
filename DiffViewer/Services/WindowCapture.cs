using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DiffViewer.Services;

internal static class WindowCapture
{
    public static object Save(Window window, string path)
    {
        if (!Path.IsPathFullyQualified(path) || !Path.GetExtension(path).Equals(".png", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Specify a PNG output path.");

        var visibleWindow = window.OwnedWindows.Cast<Window>().LastOrDefault(owned => owned.IsVisible) ?? window;
        var content = visibleWindow is MainWindow { OpenSidePicker: { } header }
            ? header.PickerView : (FrameworkElement)visibleWindow.Content;
        content.UpdateLayout();
        var dpi = VisualTreeHelper.GetDpi(content);
        var image = new RenderTargetBitmap((int)Math.Ceiling(content.ActualWidth * dpi.DpiScaleX),
            (int)Math.Ceiling(content.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY,
            PixelFormats.Pbgra32);
        // The window paints its background outside the content visual.
        var visual = new DrawingVisual();
        var bounds = new Rect(content.RenderSize);
        using (var drawing = visual.RenderOpen())
        {
            drawing.DrawRectangle(visibleWindow.Background, null, bounds);
            drawing.DrawRectangle(new VisualBrush(content), null, bounds);
        }
        image.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        encoder.Save(output);
        return new { path, width = image.PixelWidth, height = image.PixelHeight };
    }
}
