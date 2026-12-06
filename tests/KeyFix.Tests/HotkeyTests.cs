using KeyFix.Core.Settings;

namespace KeyFix.Tests;

public class HotkeyTests
{
    [Theory]
    [InlineData("Ctrl+Alt+Space", HotkeyModifiers.Control | HotkeyModifiers.Alt, 0x20u)]
    [InlineData("control + shift + f9", HotkeyModifiers.Control | HotkeyModifiers.Shift, 0x78u)]
    [InlineData("Win+Shift+S", HotkeyModifiers.Win | HotkeyModifiers.Shift, 0x53u)]
    [InlineData("Alt+OemComma", HotkeyModifiers.Alt, 0xBCu)]
    public void TryParse_AcceptsValidGestures(string text, HotkeyModifiers modifiers, uint key)
    {
        Assert.True(HotkeyGesture.TryParse(text, out var gesture, out var error), error);
        Assert.Equal(modifiers, gesture.Modifiers);
        Assert.Equal(key, gesture.VirtualKey);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Space")]
    [InlineData("Ctrl")]
    [InlineData("Ctrl+Alt")]
    [InlineData("Ctrl+A+B")]
    [InlineData("Ctrl+NotAKey")]
    [InlineData("Ctrl+Alt+Delete")]
    [InlineData("Alt+Tab")]
    [InlineData("Win+L")]
    public void TryParse_RejectsInvalidGestures(string text)
    {
        Assert.False(HotkeyGesture.TryParse(text, out _, out var error));
        Assert.NotEmpty(error);
    }

    [Fact]
    public void Format_RoundTrips()
    {
        var gesture = HotkeyGesture.Parse("Shift+Ctrl+Alt+E");
        Assert.Equal("Ctrl+Alt+Shift+E", gesture.ToString());
        Assert.True(HotkeyGesture.TryParse(gesture.ToString(), out var roundTrip, out _));
        Assert.Equal(gesture, roundTrip);
    }

    [Fact]
    public void EmptyGesture_HasNoModifier()
    {
        Assert.True(HotkeyGesture.Empty.IsEmpty);
        Assert.False(HotkeyGesture.Empty.HasModifier);
        Assert.Equal(string.Empty, HotkeyGesture.Empty.ToString());
    }
}
