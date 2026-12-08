using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Input;
using DiffViewer.Services;
using DiffViewer.Tests.Services;
using DiffViewer.ViewModels;
using DiffViewer.Views;
using FluentAssertions;
using ICSharpCode.AvalonEdit;
using Xunit;

namespace DiffViewer.Tests.Views;

public class DiffPaneViewMouseWheelTests
{
    [StaFact]
    public void ControlWheel_FromEachTextArea_ZoomsAndPersistsWhileOrdinaryWheelPassesThrough()
    {
        using var temp = new TempRepo();
        using var repository = new RepositoryService(temp.Path);
        var settingsPath = Path.Combine(temp.Path, "settings.json");
        var settings = new SettingsService(settingsPath);
        settings.Update(current => current with { FontSize = 11 });
        using var pane = new DiffPaneViewModel(repository, settingsService: settings);
        var view = new DiffPaneView { DataContext = pane };
        view.Measure(new System.Windows.Size(960, 480));
        view.Arrange(new System.Windows.Rect(0, 0, 960, 480));

        var originalKeys = new byte[256];
        GetKeyboardState(originalKeys).Should().BeTrue();
        try
        {
            var keys = (byte[])originalKeys.Clone();
            SetControl(keys, down: false);
            Wheel(view, "LeftEditor", 120).Should().BeFalse();
            pane.FontSize.Should().Be(11);

            SetControl(keys, down: true);
            Wheel(view, "LeftEditor", 120).Should().BeTrue();
            pane.FontSize.Should().Be(12);
            Wheel(view, "RightEditor", -120).Should().BeTrue();
            pane.FontSize.Should().Be(11);

            pane.IsSideBySide = false;
            Wheel(view, "InlineEditor", -120).Should().BeTrue();
            new SettingsService(settingsPath).Current.FontSize.Should().Be(10);
        }
        finally
        {
            SetKeyboardState(originalKeys).Should().BeTrue();
            view.DataContext = null;
        }
    }

    private static bool Wheel(DiffPaneView view, string editorName, int delta)
    {
        var editor = (TextEditor)view.FindName(editorName);
        editor.ApplyTemplate();
        var wheel = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, delta)
        {
            RoutedEvent = Mouse.PreviewMouseWheelEvent,
        };
        editor.TextArea.RaiseEvent(wheel);
        return wheel.Handled;
    }

    private static void SetControl(byte[] keys, bool down)
    {
        keys[KeyInterop.VirtualKeyFromKey(Key.LeftCtrl)] = down ? (byte)0x80 : (byte)0;
        keys[KeyInterop.VirtualKeyFromKey(Key.RightCtrl)] = 0;
        keys[0x11] = keys[KeyInterop.VirtualKeyFromKey(Key.LeftCtrl)]; // VK_CONTROL
        SetKeyboardState(keys).Should().BeTrue();
    }

    [DllImport("user32.dll")]
    private static extern bool GetKeyboardState([Out] byte[] keys);

    [DllImport("user32.dll")]
    private static extern bool SetKeyboardState(byte[] keys);
}
