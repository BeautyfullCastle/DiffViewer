using System.Windows;
using System.Windows.Media;
using FluentAssertions;
using Xunit;

namespace DiffViewer.Tests.Rendering;

public class ThemeResourcesTests
{
    [StaFact]
    public void SwitchingTheme_RecolorsExistingControlsAndProvidesAllLightBrushes()
    {
        var light = Load("Light");
        var dark = Load("Dark");
        var label = new System.Windows.Controls.TextBlock();
        label.Resources.MergedDictionaries.Add(light);
        label.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextBrush");
        label.Foreground.Should().Be(light["TextBrush"]);

        label.Resources.MergedDictionaries[0] = dark;
        label.Foreground.Should().Be(dark["TextBrush"]);
        foreach (string key in light.Keys)
            dark[key].Should().BeOfType<SolidColorBrush>(key);

        label.Resources.MergedDictionaries[0] = light;
        label.Foreground.Should().Be(light["TextBrush"]);
    }

    private static ResourceDictionary Load(string name) =>
        (ResourceDictionary)Application.LoadComponent(
            new Uri($"/DiffViewer;component/Resources/Themes/{name}.xaml", UriKind.Relative));
}
