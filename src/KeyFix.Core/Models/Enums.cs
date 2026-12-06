namespace KeyFix.Core.Models;

/// <summary>Direction of a layout conversion.</summary>
public enum LayoutDirection
{
    Auto = 0,
    PersianToEnglish = 1,
    EnglishToPersian = 2
}

public enum LanguageKind
{
    Unknown = 0,
    Persian = 1,
    English = 2
}

/// <summary>Identifies what the user asked KeyFix to do.</summary>
public enum FixSource
{
    Smart = 0,
    ForcePersian = 1,
    ForceEnglish = 2,
    Auto = 3
}

public enum AutoFixMode
{
    Off = 0,
    AlertOnly = 1,
    Suggest = 2,
    AutoFix = 3
}

public enum TextUnit
{
    Word = 0,
    Line = 1
}

public enum ReplacementMethod
{
    TypeText = 0,
    ClipboardPaste = 1
}

public enum FixTargetKind
{
    None = 0,
    Selection = 1,
    TypedBuffer = 2
}

/// <summary>Result of applying a fix, used by the undo manager.</summary>
public sealed record FixRecord(
    FixTargetKind TargetKind,
    string Before,
    string After,
    string? TrailingSuffix,
    IntPtr WindowHandle,
    int ProcessId,
    long InputSequence,
    DateTime TimestampUtc,
    bool WasAutoFix);
