using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using KeyFix.App.Native;
using KeyFix.Core.Settings;

namespace KeyFix.App.Platform;

public enum HotkeyAction
{
    SmartFix = 1,
    ForcePersian = 2,
    ForceEnglish = 3,
    Undo = 4
}

public sealed class HotkeyManager : IDisposable
{
    private readonly HwndSource _window;
    private bool _disposed;

    public HotkeyManager()
    {
        var parameters = new HwndSourceParameters("KeyFix.HotkeyWindow")
        {
            ParentWindow = NativeMethods.HWND_MESSAGE,
            WindowStyle = 0,
            Width = 0,
            Height = 0
        };
        _window = new HwndSource(parameters);
        _window.AddHook(WndProc);
    }

    public event EventHandler<HotkeyAction>? HotkeyPressed;

    public bool TryApply(
        AppSettings settings,
        out IReadOnlyList<string> errors)
    {
        var list = new List<string>();
        UnregisterAll();

        var gestures = new (HotkeyAction Action, HotkeyGesture Gesture, string Label)[]
        {
            (HotkeyAction.SmartFix, settings.SmartFixGesture, "اصلاح هوشمند"),
            (HotkeyAction.ForcePersian, settings.ForcePersianGesture, "تبدیل به فارسی"),
            (HotkeyAction.ForceEnglish, settings.ForceEnglishGesture, "تبدیل به انگلیسی"),
            (HotkeyAction.Undo, settings.UndoGesture, "بازگشت")
        };

        var seen = new Dictionary<HotkeyGesture, string>();
        foreach (var item in gestures)
        {
            if (item.Gesture.IsEmpty)
            {
                list.Add($"{item.Label}: میانبر معتبر نیست.");
                continue;
            }

            if (seen.TryGetValue(item.Gesture, out var otherLabel))
            {
                list.Add($"{item.Label}: با میانبر «{otherLabel}» یکسان است.");
                continue;
            }

            seen[item.Gesture] = item.Label;
            uint modifiers = ToNativeModifiers(item.Gesture.Modifiers) | NativeMethods.MOD_NOREPEAT;
            if (!NativeMethods.RegisterHotKey(_window.Handle, (int)item.Action, modifiers, item.Gesture.VirtualKey))
            {
                int error = Marshal.GetLastWin32Error();
                list.Add($"{item.Label}: ثبت میانبر ناموفق بود (کد {error}). احتمالاً برنامه دیگری از آن استفاده می‌کند.");
            }
        }

        errors = list;
        return list.Count == 0;
    }

    public void UnregisterAll()
    {
        foreach (HotkeyAction action in Enum.GetValues<HotkeyAction>())
        {
            try { NativeMethods.UnregisterHotKey(_window.Handle, (int)action); }
            catch { /* ignored */ }
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY)
        {
            var action = (HotkeyAction)wParam.ToInt32();
            if (Enum.IsDefined(action))
            {
                handled = true;
                try { HotkeyPressed?.Invoke(this, action); }
                catch { /* never propagate through the message loop */ }
            }
        }

        return IntPtr.Zero;
    }

    private static uint ToNativeModifiers(HotkeyModifiers modifiers)
    {
        uint native = 0;
        if (modifiers.HasFlag(HotkeyModifiers.Alt)) native |= NativeMethods.MOD_ALT;
        if (modifiers.HasFlag(HotkeyModifiers.Control)) native |= NativeMethods.MOD_CONTROL;
        if (modifiers.HasFlag(HotkeyModifiers.Shift)) native |= NativeMethods.MOD_SHIFT;
        if (modifiers.HasFlag(HotkeyModifiers.Win)) native |= NativeMethods.MOD_WIN;
        return native;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        UnregisterAll();
        _window.Dispose();
    }
}
