using KeyFix.App.Native;
using KeyFix.App.Platform;
using KeyFix.Core.Keyboard;

namespace KeyFix.App.Platform;

public sealed class LayoutSwitchService
{
    /// <summary>
    /// Asks the foreground window to switch its input language. We never simulate Win+Space or
    /// Alt+Shift, so the user's other windows and the global layout state are left alone.
    /// </summary>
    public bool TrySwitch(ForegroundContext context, KeyboardLayout target)
    {
        if (!context.IsValid || target.Handle == IntPtr.Zero) return false;
        if (target.LanguageKind == Core.Models.LanguageKind.Unknown) return false;

        try
        {
            return NativeMethods.PostMessage(
                context.WindowHandle,
                NativeMethods.WM_INPUTLANGCHANGEREQUEST,
                IntPtr.Zero,
                target.Handle);
        }
        catch
        {
            return false;
        }
    }
}
