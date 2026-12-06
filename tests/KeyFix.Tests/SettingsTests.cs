using System.Text.Json;
using System.Text.Json.Serialization;
using KeyFix.Core.Models;
using KeyFix.Core.Settings;

namespace KeyFix.Tests;

public class SettingsTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    [Fact]
    public void Defaults_AreSafe()
    {
        var settings = AppSettings.CreateDefault();
        Assert.True(settings.Enabled);
        Assert.Equal(AutoFixMode.Off, settings.AutoFixMode);
        Assert.Equal("Ctrl+Alt+Space", settings.SmartFixGesture.ToString());
        Assert.Contains("KeePass.exe", settings.ExcludedProcesses);
        Assert.True(settings.RestoreClipboard);
        Assert.False(settings.Autostart);
    }

    [Fact]
    public void Normalize_RepairsInvalidHotkeysAndClampsValues()
    {
        var settings = AppSettings.CreateDefault();
        settings.Hotkeys.SmartFix = "nonsense";
        settings.AutoFixConfidence = 2;
        settings.UndoWindowSeconds = -5;
        settings.ExcludedProcesses = new List<string> { " ", "foo.exe", "FOO.EXE" };

        settings.Normalize();

        Assert.Equal("Ctrl+Alt+Space", settings.Hotkeys.SmartFix);
        Assert.Equal(0.99, settings.AutoFixConfidence);
        Assert.Equal(5, settings.UndoWindowSeconds);
        Assert.Single(settings.ExcludedProcesses);
        Assert.Equal("foo.exe", settings.ExcludedProcesses[0]);
    }

    [Fact]
    public void Clone_IsDeepForLists()
    {
        var original = AppSettings.CreateDefault();
        var clone = original.Clone();
        clone.ExcludedProcesses.Add("test.exe");
        clone.Hotkeys.Undo = "Ctrl+Alt+U";
        Assert.DoesNotContain("test.exe", original.ExcludedProcesses);
        Assert.Equal("Ctrl+Alt+Z", original.Hotkeys.Undo);
    }

    [Theory]
    [InlineData("KeePass.exe", true)]
    [InlineData("KEEPASS.EXE", true)]
    [InlineData("notepad.exe", false)]
    [InlineData(null, false)]
    public void ExcludedProcesses_AreCaseInsensitive(string? process, bool expected)
    {
        var settings = AppSettings.CreateDefault();
        Assert.Equal(expected, settings.IsExcludedProcess(process));
    }

    [Fact]
    public void Json_RoundTrip_PreservesSettings()
    {
        var settings = AppSettings.CreateDefault();
        settings.AutoFixMode = AutoFixMode.Suggest;
        settings.Hotkeys.SmartFix = "Ctrl+Shift+Space";
        settings.IgnoredWords.Add("تست");
        settings.ExcludedProcesses.Add("custom.exe");

        var json = JsonSerializer.Serialize(settings, JsonOptions);
        var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);

        Assert.NotNull(loaded);
        Assert.Equal(AutoFixMode.Suggest, loaded!.AutoFixMode);
        Assert.Equal("Ctrl+Shift+Space", loaded.Hotkeys.SmartFix);
        Assert.Contains("تست", loaded.IgnoredWords);
        Assert.Contains("custom.exe", loaded.ExcludedProcesses);
    }
}
