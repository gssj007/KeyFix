using System.Windows.Automation;
using KeyFix.App.Native;

namespace KeyFix.App.Platform;

public enum SelectionCaptureStatus
{
    None = 0,
    Success = 1,
    PasswordBlocked = 2,
    TooLong = 3,
    Unsupported = 4
}

public sealed record SelectionCapture(
    SelectionCaptureStatus Status,
    string Text,
    bool UsedClipboard,
    ClipboardSnapshot? Snapshot,
    uint ClipboardSequence)
{
    public static SelectionCapture None { get; } =
        new(SelectionCaptureStatus.None, string.Empty, false, null, 0);
}

/// <summary>
/// Reads the current selection using UI Automation first and a guarded clipboard fallback second.
/// Terminals are skipped because Ctrl+C in a console can interrupt or execute commands.
/// </summary>
public sealed class SelectionService
{
    public const int MaxSelectionLength = 4000;

    private readonly ClipboardService _clipboard;
    private readonly TextInjectionService _injection;
    private readonly SensitiveContextService _sensitive;

    public SelectionService(
        ClipboardService clipboard,
        TextInjectionService injection,
        SensitiveContextService sensitive)
    {
        _clipboard = clipboard;
        _injection = injection;
        _sensitive = sensitive;
    }

    public async Task<SelectionCapture> CaptureAsync(
        ForegroundContext context,
        bool allowClipboardFallback)
    {
        if (!context.IsValid) return SelectionCapture.None;
        if (context.IsTerminal) return SelectionCapture.None;

        if (_sensitive.IsPasswordField(context.WindowHandle))
            return new SelectionCapture(SelectionCaptureStatus.PasswordBlocked, string.Empty, false, null, 0);

        // 1) UI Automation: no clipboard side effects.
        var uiText = TryGetUiSelection(out bool uiAvailable);
        if (uiText is { Length: > 0 })
        {
            var status = uiText.Length > MaxSelectionLength
                ? SelectionCaptureStatus.TooLong
                : SelectionCaptureStatus.Success;
            return new SelectionCapture(status, uiText, false, null, 0);
        }

        if (!allowClipboardFallback) return SelectionCapture.None;
        if (context.IsElevated && !ForegroundContextService.IsProcessElevated(Environment.ProcessId))
            return SelectionCapture.None;
        if (ForegroundContextService.IsClipboardFallbackBlocked(context.ProcessName))
            return SelectionCapture.None;

        // 2) Clipboard fallback for apps whose UIA provider does not expose selection.
        var snapshot = _clipboard.Capture();
        uint before = NativeMethods.GetClipboardSequenceNumber();
        if (!_injection.SendCtrlC())
        {
            _clipboard.Restore(snapshot);
            return SelectionCapture.None;
        }

        uint sequence = before;
        for (int i = 0; i < 12; i++)
        {
            await Task.Delay(35).ConfigureAwait(false);
            sequence = NativeMethods.GetClipboardSequenceNumber();
            if (sequence != before) break;
        }

        if (sequence == before)
        {
            _clipboard.Restore(snapshot);
            return SelectionCapture.None;
        }

        string? text = null;
        for (int i = 0; i < 10; i++)
        {
            await Task.Delay(30).ConfigureAwait(false);
            text = _clipboard.GetText();
            if (!string.IsNullOrEmpty(text)) break;
        }

        var currentForeground = NativeMethods.GetForegroundWindow();
        if (currentForeground != context.WindowHandle)
        {
            _clipboard.RestoreIfUnchanged(snapshot, sequence);
            return SelectionCapture.None;
        }

        // Restore later only if the clipboard still holds the copy we just made.
        _clipboard.ScheduleRestore(snapshot, sequence, 150);

        if (string.IsNullOrEmpty(text)) return new SelectionCapture(SelectionCaptureStatus.None, string.Empty, true, snapshot, sequence);
        if (text.Length > MaxSelectionLength)
            return new SelectionCapture(SelectionCaptureStatus.TooLong, text, true, snapshot, sequence);

        return new SelectionCapture(SelectionCaptureStatus.Success, text, true, snapshot, sequence);
    }

    private static string? TryGetUiSelection(out bool available)
    {
        available = false;
        try
        {
            var focused = AutomationElement.FocusedElement;
            if (focused is null) return null;
            available = true;

            if (focused.Current.IsPassword) return null;

            if (!focused.TryGetCurrentPattern(TextPattern.Pattern, out var patternObject))
                return null;

            var textPattern = (TextPattern)patternObject;
            var ranges = textPattern.GetSelection();
            if (ranges.Length == 0) return null;

            // A collapsed caret returns an empty string; a real selection returns its text.
            string selected = ranges[0].GetText(MaxSelectionLength + 1);
            return string.IsNullOrEmpty(selected) ? null : selected;
        }
        catch
        {
            return null;
        }
    }
}
