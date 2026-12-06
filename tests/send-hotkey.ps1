param(
    [ValidateSet('smart', 'undo', 'persian', 'english')]
    [string]$Action = 'smart'
)

Add-Type @'
using System;
using System.Runtime.InteropServices;
using System.Threading;

public static class KeyFixHotkeySender
{
    [DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    public static void Send(byte modifier2, byte key)
    {
        keybd_event(0x11, 0x1D, 0, UIntPtr.Zero); Thread.Sleep(45);
        if (modifier2 != 0) { keybd_event(modifier2, 0x38, 0, UIntPtr.Zero); Thread.Sleep(45); }
        keybd_event(key, 0, 0, UIntPtr.Zero); Thread.Sleep(45);
        keybd_event(key, 0, 2, UIntPtr.Zero); Thread.Sleep(45);
        if (modifier2 != 0) { keybd_event(modifier2, 0x38, 2, UIntPtr.Zero); Thread.Sleep(45); }
        keybd_event(0x11, 0x1D, 2, UIntPtr.Zero); Thread.Sleep(100);
    }
}
'@

switch ($Action) {
    'smart'   { [KeyFixHotkeySender]::Send(0x12, 0x20) } # Ctrl+Alt+Space
    'undo'    { [KeyFixHotkeySender]::Send(0x12, 0x5A) } # Ctrl+Alt+Z
    'persian' { [KeyFixHotkeySender]::Send(0x12, 0x46) } # Ctrl+Alt+F
    'english' { [KeyFixHotkeySender]::Send(0x12, 0x45) } # Ctrl+Alt+E
}
