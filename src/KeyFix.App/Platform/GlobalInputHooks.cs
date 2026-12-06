using System.ComponentModel;
using System.Runtime.InteropServices;
using KeyFix.App.Native;

namespace KeyFix.App.Platform;

public sealed class GlobalKeyDownEventArgs : EventArgs
{
    public GlobalKeyDownEventArgs(int virtualKey, int scanCode, bool isSystemKey)
    {
        VirtualKey = virtualKey;
        ScanCode = scanCode;
        IsSystemKey = isSystemKey;
    }

    public int VirtualKey { get; }
    public int ScanCode { get; }
    public bool IsSystemKey { get; }
    public bool Handled { get; set; }
}

/// <summary>
/// Low-level keyboard/mouse hooks. The keyboard hook only feeds the in-memory typing buffer and is
/// removed entirely when KeyFix is disabled. Nothing is written to disk and injected keys from
/// KeyFix itself are ignored.
/// </summary>
public sealed class GlobalInputHooks : IDisposable
{
    private readonly NativeMethods.LowLevelKeyboardProc _keyboardProc;
    private readonly NativeMethods.LowLevelMouseProc _mouseProc;
    private IntPtr _keyboardHook;
    private IntPtr _mouseHook;

    public GlobalInputHooks()
    {
        _keyboardProc = KeyboardCallback;
        _mouseProc = MouseCallback;
    }

    public event EventHandler<GlobalKeyDownEventArgs>? KeyDown;
    public event EventHandler? MouseClick;
    public bool IsRunning => _keyboardHook != IntPtr.Zero;

    /// <summary>
    /// Diagnostic/automated-test only. Normal builds ignore all injected keyboard input (LLKHF_INJECTED),
    /// which also prevents synthetic events from populating the in-memory buffer.
    /// </summary>
    public bool AcceptInjectedInput { get; set; }

    public void Start()
    {
        if (IsRunning) return;

        IntPtr module = NativeMethods.GetModuleHandle(null);
        _keyboardHook = NativeMethods.SetWindowsHookEx(
            NativeMethods.WH_KEYBOARD_LL, _keyboardProc, module, 0);
        if (_keyboardHook == IntPtr.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "نصب قلاب صفحه‌کلید ناموفق بود.");

        try
        {
            _mouseHook = NativeMethods.SetWindowsHookEx(
                NativeMethods.WH_MOUSE_LL, _mouseProc, module, 0);
        }
        catch
        {
            _mouseHook = IntPtr.Zero;
        }
    }

    public void Stop()
    {
        if (_keyboardHook != IntPtr.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_keyboardHook);
            _keyboardHook = IntPtr.Zero;
        }

        if (_mouseHook != IntPtr.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_mouseHook);
            _mouseHook = IntPtr.Zero;
        }
    }

    private IntPtr KeyboardCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (nCode >= 0 && (wParam == NativeMethods.WM_KEYDOWN || wParam == NativeMethods.WM_SYSKEYDOWN))
            {
                var data = Marshal.PtrToStructure<NativeMethods.KBDLLHOOKSTRUCT>(lParam);
                bool injected = (data.flags & NativeMethods.LLKHF_INJECTED) != 0;
                bool fromKeyFix = data.dwExtraInfo == NativeMethods.Marker;
                if (!fromKeyFix && (!injected || AcceptInjectedInput))
                {
                    var args = new GlobalKeyDownEventArgs(
                        (int)data.vkCode, (int)data.scanCode, wParam == NativeMethods.WM_SYSKEYDOWN);
                    KeyDown?.Invoke(this, args);
                    if (args.Handled) return new IntPtr(1);
                }
            }
        }
        catch
        {
            // A hook must never break keyboard input.
        }

        return NativeMethods.CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
    }

    private IntPtr MouseCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (nCode >= 0 &&
                (wParam == NativeMethods.WM_LBUTTONDOWN || wParam == NativeMethods.WM_RBUTTONDOWN ||
                 wParam == NativeMethods.WM_MBUTTONDOWN || wParam == NativeMethods.WM_XBUTTONDOWN))
            {
                MouseClick?.Invoke(this, EventArgs.Empty);
            }
        }
        catch
        {
            // ignored
        }

        return NativeMethods.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    public void Dispose() => Stop();
}
