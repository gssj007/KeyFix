using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using KeyFix.App.Native;

namespace KeyFix.App.Platform;

public sealed record ForegroundContext(
    IntPtr WindowHandle,
    int ProcessId,
    string ProcessName,
    string ClassName,
    string WindowTitle,
    bool IsTerminal,
    bool IsElevated,
    bool IsSelf)
{
    public static ForegroundContext Empty { get; } = new(
        IntPtr.Zero, 0, string.Empty, string.Empty, string.Empty, false, false, false);

    public bool IsValid => WindowHandle != IntPtr.Zero && ProcessId > 0;
    public string ProcessNameWithExtension =>
        ProcessName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? ProcessName : ProcessName + ".exe";
}

public sealed class ForegroundContextService
{
    private static readonly HashSet<string> TerminalClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "ConsoleWindowClass",
        "CASCADIA_HOSTING_WINDOW_CLASS"
    };

    private static readonly HashSet<string> TerminalProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "WindowsTerminal.exe", "WindowsTerminalPreview.exe", "OpenConsole.exe", "conhost.exe",
        "mintty.exe", "wezterm-gui.exe", "alacritty.exe", "Tabby.exe", "Hyper.exe", "wt.exe"
    };

    private static readonly HashSet<string> ClipboardFallbackBlocked = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer.exe", "photoshop.exe", "illustrator.exe", "blender.exe", "premiere pro.exe",
        "after effects.exe", "acrobat.exe", "acrord32.exe", "winrar.exe", "7zfm.exe",
        "vlc.exe", "spotify.exe", "steam.exe"
    };

    private readonly object _cacheLock = new();
    private readonly Dictionary<int, (string Name, bool Elevated, DateTime At)> _processCache = new();
    private bool? _selfElevated;

    public static bool IsTerminalProcess(string processName, string className)
    {
        // Console host classes cover cmd.exe / powershell.exe even though their process name is
        // generic. Terminal hosts (Windows Terminal, conhost, etc.) are identified by process.
        // A PowerShell process hosting a GUI window is NOT a terminal.
        if (TerminalClasses.Contains(className)) return true;
        var name = processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? processName
            : processName + ".exe";
        return TerminalProcesses.Contains(name);
    }

    public static bool IsClipboardFallbackBlocked(string processName) =>
        ClipboardFallbackBlocked.Contains(processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? processName
            : processName + ".exe");

    public ForegroundContext Capture()
    {
        try
        {
            IntPtr hwnd = NativeMethods.GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return ForegroundContext.Empty;

            NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0) return ForegroundContext.Empty;

            var process = GetProcessInfo((int)pid);
            var className = GetClassName(hwnd);
            var title = GetWindowTitle(hwnd);

            return new ForegroundContext(
                hwnd,
                (int)pid,
                process.Name,
                className,
                title,
                IsTerminalProcess(process.Name, className),
                process.Elevated,
                pid == Environment.ProcessId);
        }
        catch
        {
            return ForegroundContext.Empty;
        }
    }

    public bool IsSelfElevated()
    {
        _selfElevated ??= IsProcessElevated(Environment.ProcessId);
        return _selfElevated.Value;
    }

    public static bool IsProcessElevated(int pid)
    {
        IntPtr process = IntPtr.Zero;
        IntPtr token = IntPtr.Zero;
        try
        {
            process = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)pid);
            if (process == IntPtr.Zero) return false;
            if (!NativeMethods.OpenProcessToken(process, NativeMethods.TOKEN_QUERY, out token)) return false;
            if (!NativeMethods.GetTokenInformation(
                    token, NativeMethods.TokenElevation, out uint elevated, sizeof(uint), out _))
                return false;
            return elevated != 0;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (token != IntPtr.Zero) NativeMethods.CloseHandle(token);
            if (process != IntPtr.Zero) NativeMethods.CloseHandle(process);
        }
    }

    private (string Name, bool Elevated, DateTime At) GetProcessInfo(int pid)
    {
        lock (_cacheLock)
        {
            if (_processCache.TryGetValue(pid, out var cached) &&
                DateTime.UtcNow - cached.At < TimeSpan.FromSeconds(10))
            {
                return cached;
            }
        }

        string name = "unknown.exe";
        try
        {
            using var process = Process.GetProcessById(pid);
            name = process.ProcessName;
            if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name += ".exe";
        }
        catch
        {
            // Access denied / process exited: keep placeholder.
        }

        var result = (name, IsProcessElevated(pid), DateTime.UtcNow);
        lock (_cacheLock) _processCache[pid] = result;
        return result;
    }

    private static string GetClassName(IntPtr hwnd)
    {
        try
        {
            var sb = new StringBuilder(256);
            NativeMethods.GetClassName(hwnd, sb, sb.Capacity);
            return sb.ToString();
        }
        catch
        {
            return string.Empty;
        }
    }

    private static string GetWindowTitle(IntPtr hwnd)
    {
        try
        {
            int length = NativeMethods.GetWindowTextLength(hwnd);
            if (length <= 0) return string.Empty;
            var sb = new StringBuilder(Math.Min(length + 1, 512));
            NativeMethods.GetWindowText(hwnd, sb, sb.Capacity);
            return sb.ToString();
        }
        catch
        {
            return string.Empty;
        }
    }
}
