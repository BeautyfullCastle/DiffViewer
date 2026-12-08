using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using DiffViewer.Models;
using DiffViewer.Services;
using FluentAssertions;
using Xunit;

namespace DiffViewer.Tests.Services;

public sealed class WindowSettingsCommandTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(), "DiffViewer.WindowSettingsCommandTests", Guid.NewGuid().ToString("N"));
    private readonly SettingsService _settings;

    public WindowSettingsCommandTests()
    {
        Directory.CreateDirectory(_directory);
        _settings = new SettingsService(Path.Combine(_directory, "settings.json"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_directory, recursive: true); } catch { }
    }

    [Fact]
    public void Get_ReturnsAllSettingsOrOneCaseInsensitiveKey()
    {
        var all = WindowSettingsCommand.Execute(new[] { "settings", "get" }, _settings, null);
        var theme = WindowSettingsCommand.Execute(new[] { "settings", "get", "Theme" }, _settings, null);
        var editor = WindowSettingsCommand.Execute(new[] { "settings", "get", "externalEditorPath" }, _settings, null);

        all.Should().BeOfType<JsonObject>().Which["fontSize"]!.GetValue<double>().Should().Be(11);
        theme.Should().BeAssignableTo<JsonValue>().Which.GetValue<string>().Should().Be("Light");
        editor.Should().BeOfType<JsonElement>().Which.ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public void Set_UpdatesOneSettingAndPreservesUnrelatedSettings()
    {
        _settings.Save(_settings.Current with
        {
            FontFamily = "Cascadia Code", WordWrap = true, SuppressRevertFileConfirmation = true,
        });

        var result = WindowSettingsCommand.Execute(
            new[] { "settings", "set", "theme", "dark" }, _settings, null);

        result.Should().BeAssignableTo<JsonValue>().Which.GetValue<string>().Should().Be("Dark");
        _settings.Current.Theme.Should().Be(AppTheme.Dark);
        _settings.Current.FontFamily.Should().Be("Cascadia Code");
        _settings.Current.WordWrap.Should().BeTrue();
        _settings.Current.SuppressRevertFileConfirmation.Should().BeTrue();
    }

    [Fact]
    public void Set_ParsesTypedValuesAndReturnsEffectiveClampedValue()
    {
        WindowSettingsCommand.Execute(
            new[] { "settings", "set", "pullRequestPollIntervalSeconds", "10" }, _settings, null);
        WindowSettingsCommand.Execute(
            new[] { "settings", "set", "externalEditorPath", "code.exe" }, _settings, null);
        WindowSettingsCommand.Execute(
            new[] { "settings", "set", "fontSize", "100" }, _settings, null);
        WindowSettingsCommand.Execute(
            new[] { "settings", "set", "tabWidth", "0" }, _settings, null);
        WindowSettingsCommand.Execute(
            new[] { "settings", "set", "largeFileThresholdBytes", "0" }, _settings, null);
        WindowSettingsCommand.Execute(
            new[] { "settings", "set", "colorScheme", "{\"type\":\"PRESET\",\"name\":\"Classic\"}" },
            _settings,
            null);

        _settings.Current.PullRequestPollIntervalSeconds.Should().Be(AppSettings.PullRequestPollIntervalSecondsMin);
        _settings.Current.ExternalEditorPath.Should().Be("code.exe");
        _settings.Current.FontSize.Should().Be(72);
        _settings.Current.TabWidth.Should().Be(1);
        _settings.Current.LargeFileThresholdBytes.Should().Be(1024 * 1024);
        _settings.Current.ColorScheme.Should().Be(ColorSchemeChoice.Preset(ColorSchemePresetName.Classic));
    }

    [Theory]
    [InlineData("missing", "value")]
    [InlineData("schemaVersion", "12")]
    [InlineData("wordWrap", "perhaps")]
    [InlineData("theme", "nocturne")]
    public void Set_RejectsUnknownReadOnlyAndInvalidValues(string key, string value)
    {
        var act = () => WindowSettingsCommand.Execute(
            new[] { "settings", "set", key, value }, _settings, null);

        act.Should().Throw<ArgumentException>();
    }
}
