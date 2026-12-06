using System.Runtime.InteropServices;
using KeyFix.App.Native;

namespace KeyFix.App.Platform;

/// <summary>
/// Sends Unicode text and backspaces via SendInput. Injected events are tagged so the low-level
/// hook never counts them. Enter is never sent; newline text is rejected by the caller.
/// </summary>
public sealed class TextInjectionService
{
    private static readonly UIntPtr Marker = NativeMethods.Marker;

    public async Task<bool> WaitForModifiersReleasedAsync(int timeoutMs = 1500)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (!IsDown(NativeMethods.VK_CONTROL) && !IsDown(NativeMethods.VK_MENU) && !IsDown(NativeMethods.VK_SHIFT))
                return true;
            await Task.Delay(20).ConfigureAwait(false);
        }

        return false;
    }

    public bool SendUnicodeText(string text)
    {
        if (string.IsNullOrEmpty(text)) return true;
        var inputs = new List<NativeMethods.INPUT>(text.Length * 2);
        foreach (char c in text)
        {
            if (c is '\r' or '\n') continue;
            inputs.Add(UnicodeKey(c, keyUp: false));
            inputs.Add(UnicodeKey(c, keyUp: true));
        }

        return Send(inputs);
    }

    public bool SendTextWithBackspaces(int backspaces, string text)
    {
        var inputs = new List<NativeMethods.INPUT>(Math.Max(0, backspaces) * 2 + text.Length * 2);
        for (int i = 0; i < backspaces; i++)
        {
            inputs.Add(VirtualKey(NativeMethods.VK_BACK, keyUp: false));
            inputs.Add(VirtualKey(NativeMethods.VK_BACK, keyUp: true));
        }

        foreach (char c in text)
        {
            if (c is '\r' or '\n') continue;
            inputs.Add(UnicodeKey(c, keyUp: false));
            inputs.Add(UnicodeKey(c, keyUp: true));
        }

        return Send(inputs);
    }

    public bool SendCtrlC() => SendChord(NativeMethods.VK_CONTROL, NativeMethods.VK_C);

    public bool SendCtrlV() => SendChord(NativeMethods.VK_CONTROL, NativeMethods.VK_V);

    public bool SendKey(int virtualKey)
    {
        var inputs = new[]
        {
            VirtualKey(virtualKey, keyUp: false),
            VirtualKey(virtualKey, keyUp: true)
        };
        return Send(inputs);
    }

    private static bool SendChord(int modifierVirtualKey, int keyVirtualKey)
    {
        var inputs = new[]
        {
            VirtualKey(modifierVirtualKey, keyUp: false),
            VirtualKey(keyVirtualKey, keyUp: false),
            VirtualKey(keyVirtualKey, keyUp: true),
            VirtualKey(modifierVirtualKey, keyUp: true)
        };
        return Send(inputs);
    }

    private static bool Send(IReadOnlyList<NativeMethods.INPUT> inputs)
    {
        if (inputs.Count == 0) return true;
        var array = inputs as NativeMethods.INPUT[] ?? inputs.ToArray();
        uint sent = NativeMethods.SendInput((uint)array.Length, array, Marshal.SizeOf<NativeMethods.INPUT>());
        return sent == array.Length;
    }

    public static bool IsDown(int virtualKey) => (NativeMethods.GetAsyncKeyState(virtualKey) & 0x8000) != 0;

    private static NativeMethods.INPUT UnicodeKey(char c, bool keyUp) => new()
    {
        type = NativeMethods.INPUT_KEYBOARD,
        u = new NativeMethods.INPUTUNION
        {
            ki = new NativeMethods.KEYBDINPUT
            {
                wVk = 0,
                wScan = c,
                dwFlags = NativeMethods.KEYEVENTF_UNICODE | (keyUp ? NativeMethods.KEYEVENTF_KEYUP : 0),
                time = 0,
                dwExtraInfo = Marker
            }
        }
    };

    private static NativeMethods.INPUT VirtualKey(int virtualKey, bool keyUp) => new()
    {
        type = NativeMethods.INPUT_KEYBOARD,
        u = new NativeMethods.INPUTUNION
        {
            ki = new NativeMethods.KEYBDINPUT
            {
                wVk = (ushort)virtualKey,
                wScan = 0,
                dwFlags = keyUp ? NativeMethods.KEYEVENTF_KEYUP : 0,
                time = 0,
                dwExtraInfo = Marker
            }
        }
    };
}
