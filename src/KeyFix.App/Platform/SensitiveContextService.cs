using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
using KeyFix.App.Native;

namespace KeyFix.App.Platform;

/// <summary>Detects password/credential fields before any text is read or replaced.</summary>
public sealed class SensitiveContextService
{
    private readonly object _lock = new();
    private readonly Dictionary<IntPtr, (bool IsPassword, DateTime At)> _cache = new();

    public bool IsPasswordField(IntPtr foregroundWindow)
    {
        if (foregroundWindow == IntPtr.Zero) return false;

        lock (_lock)
        {
            if (_cache.TryGetValue(foregroundWindow, out var cached) &&
                DateTime.UtcNow - cached.At < TimeSpan.FromSeconds(1))
                return cached.IsPassword;
        }

        bool password = false;
        try
        {
            var focused = AutomationElement.FocusedElement;
            if (focused is not null && focused.Current.IsPassword)
                password = true;
        }
        catch
        {
            // UIA not available; use the Win32 style fallback below.
        }

        if (!password)
        {
            try { password = FocusedEditHasPasswordStyle(foregroundWindow); }
            catch { /* ignored */ }
        }

        lock (_lock) _cache[foregroundWindow] = (password, DateTime.UtcNow);
        return password;
    }

    /// <summary>Cheap check used from the keyboard hook (no UIA call).</summary>
    public static bool FocusedEditHasPasswordStyle(IntPtr foregroundWindow)
    {
        try
        {
            uint thread = NativeMethods.GetWindowThreadProcessId(foregroundWindow, out _);
            if (thread == 0) return false;

            var info = new NativeMethods.GUITHREADINFO
            {
                cbSize = (uint)Marshal.SizeOf<NativeMethods.GUITHREADINFO>()
            };
            if (!NativeMethods.GetGUIThreadInfo(thread, ref info) || info.hwndFocus == IntPtr.Zero)
                return false;

            var sb = new StringBuilder(64);
            NativeMethods.GetClassName(info.hwndFocus, sb, sb.Capacity);
            string cls = sb.ToString();
            if (!cls.Equals("Edit", StringComparison.OrdinalIgnoreCase) &&
                !cls.Equals("RichEdit20W", StringComparison.OrdinalIgnoreCase) &&
                !cls.Equals("RichEdit50W", StringComparison.OrdinalIgnoreCase))
                return false;

            long style = NativeMethods.GetWindowLongPtr(info.hwndFocus, NativeMethods.GWL_STYLE).ToInt64();
            return (style & NativeMethods.ES_PASSWORD) != 0;
        }
        catch
        {
            return false;
        }
    }

    public void InvalidateCache()
    {
        lock (_lock) _cache.Clear();
    }
}
