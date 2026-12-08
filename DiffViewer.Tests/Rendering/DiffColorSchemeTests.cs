using System.Windows.Media;
using DiffViewer.Models;
using DiffViewer.Rendering;
using FluentAssertions;
using Xunit;

namespace DiffViewer.Tests.Rendering;

public class DiffColorSchemeTests
{
    [Theory]
    [InlineData(ColorSchemePresetName.Classic)]
    [InlineData(ColorSchemePresetName.GitHub)]
    [InlineData(ColorSchemePresetName.HighContrast)]
    [InlineData(ColorSchemePresetName.ColorblindFriendly)]
    [InlineData(ColorSchemePresetName.SolarizedLight)]
    [InlineData(ColorSchemePresetName.Pale)]
    [InlineData(ColorSchemePresetName.Monochrome)]
    public void From_Preset_ReturnsAFullyPopulatedScheme(ColorSchemePresetName name)
    {
        var scheme = DiffColorScheme.From(ColorSchemeChoice.Preset(name));

        scheme.AddedLineBackground.Should().NotBeNull();
        scheme.RemovedLineBackground.Should().NotBeNull();
        scheme.ModifiedLineBackground.Should().NotBeNull();
        scheme.AddedIntraLineBackground.Should().NotBeNull();
        scheme.RemovedIntraLineBackground.Should().NotBeNull();
    }

    [Fact]
    public void From_AllPresets_ProduceDistinctAddedLineColors()
    {
        var distinct = Enum.GetValues<ColorSchemePresetName>()
            .Select(n => ((SolidColorBrush)DiffColorScheme.From(ColorSchemeChoice.Preset(n)).AddedLineBackground).Color)
            .Distinct()
            .Count();

        // Seven presets, seven distinct added-line colors.
        distinct.Should().Be(Enum.GetValues<ColorSchemePresetName>().Length);
    }

    [Fact]
    public void From_Custom_ParsesValidHexColors()
    {
        var scheme = DiffColorScheme.From(ColorSchemeChoice.Custom(
            new ColorSchemeColors(
                AddedLineBg: "#112233",
                RemovedLineBg: "#445566",
                ModifiedLineBg: "#778899",
                AddedIntraline: "#AABBCC",
                RemovedIntraline: "#DDEEFF")));

        ((SolidColorBrush)scheme.AddedLineBackground).Color.Should().Be(Color.FromRgb(0x11, 0x22, 0x33));
        ((SolidColorBrush)scheme.RemovedLineBackground).Color.Should().Be(Color.FromRgb(0x44, 0x55, 0x66));
        ((SolidColorBrush)scheme.ModifiedLineBackground).Color.Should().Be(Color.FromRgb(0x77, 0x88, 0x99));
    }

    [Fact]
    public void From_Custom_FallsBackPerColorOnParseFailure()
    {
        var scheme = DiffColorScheme.From(ColorSchemeChoice.Custom(
            new ColorSchemeColors(
                AddedLineBg: "not-a-color",
                RemovedLineBg: "#ABCDEF",
                ModifiedLineBg: "",
                AddedIntraline: "garbage",
                RemovedIntraline: "#112233")));

        // Bad fields fall through to Classic; good fields parse normally.
        scheme.AddedLineBackground.Should().Be(DiffColorScheme.Classic.AddedLineBackground);
        ((SolidColorBrush)scheme.RemovedLineBackground).Color.Should().Be(Color.FromRgb(0xAB, 0xCD, 0xEF));
        scheme.ModifiedLineBackground.Should().Be(DiffColorScheme.Classic.ModifiedLineBackground);
    }

    [Fact]
    public void ForTheme_Light_PreservesConfiguredBrushes()
    {
        var scheme = DiffColorScheme.From(ColorSchemeChoice.Preset(ColorSchemePresetName.GitHub));

        scheme.ForTheme(AppTheme.Light).Should().BeSameAs(scheme);
    }

    [Fact]
    public void ForTheme_Dark_UsesDarkHuePreservingColors()
    {
        var scheme = DiffColorScheme.From(ColorSchemeChoice.Preset(ColorSchemePresetName.GitHub));

        var darkScheme = scheme.ForTheme(AppTheme.Dark);

        Color addedLine = ((SolidColorBrush)darkScheme.AddedLineBackground).Color;
        Color removedLine = ((SolidColorBrush)darkScheme.RemovedLineBackground).Color;
        Color addedSpan = ((SolidColorBrush)darkScheme.AddedIntraLineBackground).Color;

        addedLine.A.Should().Be(((SolidColorBrush)scheme.AddedLineBackground).Color.A);
        addedLine.Should().NotBe(removedLine);
        addedSpan.Should().NotBe(addedLine);
        ((SolidColorBrush)darkScheme.AddedIntraLineBackground).Color.A.Should()
            .Be(((SolidColorBrush)scheme.AddedIntraLineBackground).Color.A);
    }

    [Fact]
    public void ForTheme_Dark_PreservesCustomColorAlpha()
    {
        var scheme = DiffColorScheme.From(ColorSchemeChoice.Custom(
            new ColorSchemeColors("#40112233", "#80445566", "#A0778899", "#60334455", "#20446688")));

        var darkScheme = scheme.ForTheme(AppTheme.Dark);

        ((SolidColorBrush)darkScheme.AddedLineBackground).Color.A.Should().Be(0x40);
        ((SolidColorBrush)darkScheme.RemovedLineBackground).Color.A.Should().Be(0x80);
        ((SolidColorBrush)darkScheme.AddedIntraLineBackground).Color.A.Should().Be(0x60);
    }
}
