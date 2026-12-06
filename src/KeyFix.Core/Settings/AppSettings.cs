using KeyFix.Core.Models;

namespace KeyFix.Core.Settings;

public sealed class HotkeySettings
{
    public string SmartFix { get; set; } = "Ctrl+Alt+Space";
    public string ForcePersian { get; set; } = "Ctrl+Alt+F";
    public string ForceEnglish { get; set; } = "Ctrl+Alt+E";
    public string Undo { get; set; } = "Ctrl+Alt+Z";
}

public sealed class AppSettings
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public bool Enabled { get; set; } = true;

    public HotkeySettings Hotkeys { get; set; } = new();

    public string PersianLayoutId { get; set; } = "00000429";
    public string EnglishLayoutId { get; set; } = "00000409";

    public AutoFixMode AutoFixMode { get; set; } = AutoFixMode.Off;
    public double AutoFixConfidence { get; set; } = 0.85;

    public TextUnit LastTextUnit { get; set; } = TextUnit.Word;
    public ReplacementMethod SelectionReplacement { get; set; } = ReplacementMethod.TypeText;
    public bool SwitchLayoutAfterFix { get; set; } = true;
    public bool RestoreClipboard { get; set; } = true;
    public bool AllowClipboardSelectionFallback { get; set; } = true;

    public bool SoundEnabled { get; set; } = true;
    public bool NotificationsEnabled { get; set; } = true;
    public bool AutoUndoOnBackspace { get; set; } = true;
    public int UndoWindowSeconds { get; set; } = 60;

    public bool Autostart { get; set; }
    public bool StartMinimized { get; set; } = true;
    public bool ShowMainWindowOnFirstRun { get; set; } = true;

    public List<string> ExcludedProcesses { get; set; } = DefaultExcludedProcesses();
    public List<string> IgnoredWords { get; set; } = new();

    public HotkeyGesture SmartFixGesture => ParseOrEmpty(Hotkeys.SmartFix);
    public HotkeyGesture ForcePersianGesture => ParseOrEmpty(Hotkeys.ForcePersian);
    public HotkeyGesture ForceEnglishGesture => ParseOrEmpty(Hotkeys.ForceEnglish);
    public HotkeyGesture UndoGesture => ParseOrEmpty(Hotkeys.Undo);

    public static AppSettings CreateDefault() => new();

    public AppSettings Clone() => new()
    {
        SchemaVersion = SchemaVersion,
        Enabled = Enabled,
        Hotkeys = new HotkeySettings
        {
            SmartFix = Hotkeys.SmartFix,
            ForcePersian = Hotkeys.ForcePersian,
            ForceEnglish = Hotkeys.ForceEnglish,
            Undo = Hotkeys.Undo
        },
        PersianLayoutId = PersianLayoutId,
        EnglishLayoutId = EnglishLayoutId,
        AutoFixMode = AutoFixMode,
        AutoFixConfidence = AutoFixConfidence,
        LastTextUnit = LastTextUnit,
        SelectionReplacement = SelectionReplacement,
        SwitchLayoutAfterFix = SwitchLayoutAfterFix,
        RestoreClipboard = RestoreClipboard,
        AllowClipboardSelectionFallback = AllowClipboardSelectionFallback,
        SoundEnabled = SoundEnabled,
        NotificationsEnabled = NotificationsEnabled,
        AutoUndoOnBackspace = AutoUndoOnBackspace,
        UndoWindowSeconds = UndoWindowSeconds,
        Autostart = Autostart,
        StartMinimized = StartMinimized,
        ShowMainWindowOnFirstRun = ShowMainWindowOnFirstRun,
        ExcludedProcesses = new List<string>(ExcludedProcesses),
        IgnoredWords = new List<string>(IgnoredWords)
    };

    public void Normalize()
    {
        if (SchemaVersion <= 0) SchemaVersion = CurrentSchemaVersion;
        Hotkeys ??= new HotkeySettings();
        ExcludedProcesses ??= DefaultExcludedProcesses();
        IgnoredWords ??= new List<string>();
        AutoFixConfidence = Math.Clamp(AutoFixConfidence, 0.5, 0.99);
        UndoWindowSeconds = Math.Clamp(UndoWindowSeconds, 5, 600);

        Hotkeys.SmartFix = NormalizeHotkey(Hotkeys.SmartFix, "Ctrl+Alt+Space");
        Hotkeys.ForcePersian = NormalizeHotkey(Hotkeys.ForcePersian, "Ctrl+Alt+F");
        Hotkeys.ForceEnglish = NormalizeHotkey(Hotkeys.ForceEnglish, "Ctrl+Alt+E");
        Hotkeys.Undo = NormalizeHotkey(Hotkeys.Undo, "Ctrl+Alt+Z");

        ExcludedProcesses = ExcludedProcesses
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        IgnoredWords = IgnoredWords
            .Where(w => !string.IsNullOrWhiteSpace(w))
            .Select(w => w.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    public bool IsExcludedProcess(string? processName)
    {
        if (string.IsNullOrWhiteSpace(processName)) return false;
        var name = Path.GetFileName(processName.Trim());
        foreach (var excluded in ExcludedProcesses)
        {
            var candidate = Path.GetFileName(excluded.Trim());
            if (string.Equals(candidate, name, StringComparison.OrdinalIgnoreCase)) return true;
        }

        return false;
    }

    private static string NormalizeHotkey(string? text, string fallback) =>
        HotkeyGesture.TryParse(text, out var gesture, out _) ? gesture.ToString() : fallback;

    private static HotkeyGesture ParseOrEmpty(string? text) =>
        HotkeyGesture.TryParse(text, out var gesture, out _) ? gesture : HotkeyGesture.Empty;

    public static List<string> DefaultExcludedProcesses() => new()
    {
        "KeePass.exe",
        "KeePassXC.exe",
        "1Password.exe",
        "1PasswordSvc.exe",
        "Bitwarden.exe",
        "LastPass.exe",
        "Dashlane.exe",
        "Keeper.exe",
        "Enpass.exe",
        "RoboForm.exe",
        "StickyPassword.exe",
        "Authy Desktop.exe",
        "mstsc.exe",
        "consent.exe",
        "LogonUI.exe"
    };
}
