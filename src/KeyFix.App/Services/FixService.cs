using KeyFix.App.Native;
using KeyFix.App.Platform;
using KeyFix.Core.Buffers;
using KeyFix.Core.Detection;
using KeyFix.Core.Keyboard;
using KeyFix.Core.Models;
using KeyFix.Core.Settings;
using KeyFix.Core.Text;

namespace KeyFix.App.Services;

public enum FixOutcomeStatus
{
    Success = 0,
    NoText = 1,
    AlreadyCorrect = 2,
    MixedScript = 3,
    PasswordBlocked = 4,
    Excluded = 5,
    AdminRequired = 6,
    Disabled = 7,
    Busy = 8,
    Failed = 9,
    NoSelection = 10
}

public sealed record FixOutcome(
    FixOutcomeStatus Status,
    string Message,
    FixRecord? Record = null,
    LayoutDirection Direction = LayoutDirection.Auto,
    FixTargetKind TargetKind = FixTargetKind.None)
{
    public bool Success => Status == FixOutcomeStatus.Success;
}

/// <summary>
/// Applies a fix to the selection or to the last typed segment. Uses Unicode SendInput so the target
/// application never needs the destination keyboard layout, and never sends Enter.
/// </summary>
public sealed class FixService
{
    private readonly TypingBuffer _buffer;
    private readonly LayoutConversionService _conversion;
    private readonly ForegroundContextService _foreground;
    private readonly SelectionService _selection;
    private readonly TextInjectionService _injection;
    private readonly ClipboardService _clipboard;
    private readonly LayoutSwitchService _layoutSwitch;
    private readonly SensitiveContextService _sensitive;
    private readonly SemaphoreSlim _applyLock = new(1, 1);

    public FixService(
        TypingBuffer buffer,
        LayoutConversionService conversion,
        ForegroundContextService foreground,
        SelectionService selection,
        TextInjectionService injection,
        ClipboardService clipboard,
        LayoutSwitchService layoutSwitch,
        SensitiveContextService sensitive)
    {
        _buffer = buffer;
        _conversion = conversion;
        _foreground = foreground;
        _selection = selection;
        _injection = injection;
        _clipboard = clipboard;
        _layoutSwitch = layoutSwitch;
        _sensitive = sensitive;
    }

    public FixRecord? LastRecord { get; private set; }
    public event EventHandler<FixOutcome>? FixApplied;

    public async Task<FixOutcome> ApplyManualAsync(FixSource source, AppSettings settings)
    {
        if (!_applyLock.Wait(0))
            return new FixOutcome(FixOutcomeStatus.Busy, "یک اصلاح دیگر در حال انجام است.");

        try
        {
            var context = _foreground.Capture();
            var guard = CheckContext(context, settings);
            if (guard is not null) return guard;

            if (_sensitive.IsPasswordField(context.WindowHandle))
            {
                _buffer.Reset();
                return new FixOutcome(FixOutcomeStatus.PasswordBlocked, "در فیلد رمز عبور، KeyFix هیچ متنی نمی‌خواند و اصلاح نمی‌کند.");
            }

            // The user may still hold Ctrl/Alt from the hotkey. Releasing them before any
            // clipboard/typing injection prevents Ctrl+Alt+C style accidental chords.
            if (!await _injection.WaitForModifiersReleasedAsync().ConfigureAwait(true))
                return new FixOutcome(FixOutcomeStatus.Failed, "کلیدهای میانبر رها نشدند؛ دوباره تلاش کنید.");

            // 1) A real selection exposed by UI Automation.
            var selection = await _selection.CaptureAsync(context, allowClipboardFallback: false).ConfigureAwait(true);
            if (selection.Status == SelectionCaptureStatus.PasswordBlocked)
                return new FixOutcome(FixOutcomeStatus.PasswordBlocked, "فیلد فعال یک فیلد حساس/رمز است.");
            if (selection.Status == SelectionCaptureStatus.TooLong)
                return new FixOutcome(FixOutcomeStatus.Failed, "متن انتخاب‌شده بیش از حد طولانی است.");

            if (selection.Status == SelectionCaptureStatus.Success)
                return await ApplySelectionAsync(source, settings, context, selection).ConfigureAwait(true);

            // 2) Last typed text in the current window.
            if (HasRecentBuffer(context, settings, out _))
            {
                return await TryApplyBufferAsync(
                    source, settings, context, expectedOriginal: null, expectedRevision: null)
                    .ConfigureAwait(true);
            }

            // 3) Nothing typed since KeyFix started: a selection may exist in an app whose UIA
            // provider is incomplete. Use the guarded clipboard fallback only in this case.
            var clipboardSelection = await _selection
                .CaptureAsync(context, allowClipboardFallback: true)
                .ConfigureAwait(true);
            if (clipboardSelection.Status == SelectionCaptureStatus.Success)
                return await ApplySelectionAsync(source, settings, context, clipboardSelection).ConfigureAwait(true);
            if (clipboardSelection.Status == SelectionCaptureStatus.PasswordBlocked)
                return new FixOutcome(FixOutcomeStatus.PasswordBlocked, "فیلد فعال حساس است.");
            if (clipboardSelection.Status == SelectionCaptureStatus.TooLong)
                return new FixOutcome(FixOutcomeStatus.Failed, "متن انتخاب‌شده طولانی است.");

            return new FixOutcome(
                FixOutcomeStatus.NoText,
                "متنی برای اصلاح پیدا نشد. ابتدا متن را تایپ کنید یا انتخاب کنید.");
        }
        catch (Exception ex)
        {
            _ = ex;
            return new FixOutcome(FixOutcomeStatus.Failed, "اصلاح متن ناموفق بود. دوباره تلاش کنید.");
        }
        finally
        {
            _applyLock.Release();
        }
    }

    public async Task<FixOutcome> ApplySuggestionAsync(
        AutoFixSuggestion suggestion,
        AppSettings settings,
        long expectedBufferRevision)
    {
        if (!_applyLock.Wait(0))
            return new FixOutcome(FixOutcomeStatus.Busy, "یک اصلاح دیگر در حال انجام است.");

        try
        {
            var context = _foreground.Capture();
            var guard = CheckContext(context, settings);
            if (guard is not null) return guard;

            if (_sensitive.IsPasswordField(context.WindowHandle))
                return new FixOutcome(FixOutcomeStatus.PasswordBlocked, "فیلد رمز عبور پردازش نمی‌شود.");

            return await TryApplyBufferAsync(
                FixSource.Auto, settings, context, suggestion.OriginalToken, expectedBufferRevision,
                forcedDirection: suggestion.Direction).ConfigureAwait(true);
        }
        catch
        {
            return new FixOutcome(FixOutcomeStatus.Failed, "اصلاح پیشنهادی ناموفق بود.");
        }
        finally
        {
            _applyLock.Release();
        }
    }

    private async Task<FixOutcome> TryApplyBufferAsync(
        FixSource source,
        AppSettings settings,
        ForegroundContext context,
        string? expectedOriginal,
        long? expectedRevision,
        LayoutDirection? forcedDirection = null)
    {
        if (context.IsTerminal && !_buffer.IsContext(context.WindowHandle, context.ProcessId))
            return new FixOutcome(FixOutcomeStatus.NoText, "در این ترمینال هنوز متنی توسط KeyFix ثبت نشده است. کافی است متن را دوباره تایپ کنید یا از بخش تست استفاده کنید.");

        if (!_buffer.IsContext(context.WindowHandle, context.ProcessId))
            return new FixOutcome(FixOutcomeStatus.NoText, "متنی برای اصلاح پیدا نشد.");

        if (DateTime.UtcNow - _buffer.LastInputUtc > TimeSpan.FromMinutes(2))
            return new FixOutcome(FixOutcomeStatus.NoText, "آخرین تایپ قدیمی است؛ متن را دوباره تایپ کنید یا انتخاب کنید.");

        if (expectedRevision is not null && _buffer.Revision != expectedRevision.Value)
            return new FixOutcome(FixOutcomeStatus.NoText, "متن تغییر کرده است؛ پیشنهاد لغو شد.");

        var unit = context.IsTerminal ? TextUnit.Line : settings.LastTextUnit;
        var segment = _buffer.GetLastSegment(unit);
        if (segment is null)
            return new FixOutcome(FixOutcomeStatus.NoText, "متنی برای اصلاح پیدا نشد.");

        if (expectedOriginal is not null &&
            !string.Equals(segment.Core.Trim(), expectedOriginal.Trim(), StringComparison.Ordinal))
            return new FixOutcome(FixOutcomeStatus.NoText, "متن از زمان پیشنهاد تغییر کرده است.");

        var direction = forcedDirection ?? ResolveDirection(source, segment.Core);
        if (direction == LayoutDirection.Auto)
            return new FixOutcome(FixOutcomeStatus.MixedScript, "متن ترکیبی فارسی و انگلیسی است؛ برای اصلاح از میانبرهای اجباری استفاده کنید.");

        string convertedCore = _conversion.Pair.Convert(segment.Core, direction);
        if (string.Equals(convertedCore, segment.Core, StringComparison.Ordinal))
            return new FixOutcome(FixOutcomeStatus.AlreadyCorrect, "این متن از قبل درست است.", Direction: direction);

        if (segment.FullText.Length > 4000 || HasNewLine(segment.FullText))
            return new FixOutcome(FixOutcomeStatus.Failed, "اصلاح متن چندخطی یا بسیار طولانی پشتیبانی نمی‌شود.");

        if (!await _injection.WaitForModifiersReleasedAsync().ConfigureAwait(true))
            return new FixOutcome(FixOutcomeStatus.Failed, "کلیدهای میانبر رها نشدند؛ دوباره تلاش کنید.");

        var current = _foreground.Capture();
        if (!SameContext(context, current))
            return new FixOutcome(FixOutcomeStatus.Failed, "پنجره فعال تغییر کرد؛ برای امنیت، اصلاح لغو شد.");

        if (_sensitive.IsPasswordField(current.WindowHandle))
            return new FixOutcome(FixOutcomeStatus.PasswordBlocked, "فیلد فعال حساس است.");

        string replacementFull = segment.Prefix + convertedCore + segment.Suffix;
        if (!_injection.SendTextWithBackspaces(segment.DeleteElementCount, replacementFull))
            return new FixOutcome(FixOutcomeStatus.Failed, "ارسال متن به برنامه فعال ناموفق بود.");

        _buffer.ApplyReplacement(segment, convertedCore);
        SwitchLayoutIfNeeded(settings, context, direction);

        var record = new FixRecord(
            FixTargetKind.TypedBuffer,
            segment.FullText,
            replacementFull,
            null,
            context.WindowHandle,
            context.ProcessId,
            _buffer.InputSequence,
            DateTime.UtcNow,
            source == FixSource.Auto);
        LastRecord = record;

        var outcome = new FixOutcome(
            FixOutcomeStatus.Success,
            "متن اصلاح شد.",
            record,
            direction,
            FixTargetKind.TypedBuffer);
        FixApplied?.Invoke(this, outcome);
        return outcome;
    }

    private async Task<FixOutcome> ApplySelectionAsync(
        FixSource source,
        AppSettings settings,
        ForegroundContext context,
        SelectionCapture selection,
        LayoutDirection? forcedDirection = null)
    {
        string original = selection.Text;
        if (string.IsNullOrWhiteSpace(original))
            return new FixOutcome(FixOutcomeStatus.NoSelection, "متنی انتخاب نشده است.");
        if (original.Length > 4000)
            return new FixOutcome(FixOutcomeStatus.Failed, "متن انتخاب‌شده بیش از حد طولانی است.");
        if (HasNewLine(original))
            return new FixOutcome(FixOutcomeStatus.Failed, "اصلاح متن چندخطی در این نسخه پشتیبانی نمی‌شود؛ بخشی از یک خط را انتخاب کنید.");

        var direction = forcedDirection ?? ResolveDirection(source, original);
        if (direction == LayoutDirection.Auto)
            return new FixOutcome(FixOutcomeStatus.MixedScript, "متن انتخاب‌شده ترکیبی است؛ از میانبر «تبدیل به فارسی» یا «تبدیل به انگلیسی» استفاده کنید.");

        string converted = _conversion.Pair.Convert(original, direction);
        if (string.Equals(converted, original, StringComparison.Ordinal))
            return new FixOutcome(FixOutcomeStatus.AlreadyCorrect, "این متن از قبل درست است.", Direction: direction);

        if (!await _injection.WaitForModifiersReleasedAsync().ConfigureAwait(true))
            return new FixOutcome(FixOutcomeStatus.Failed, "کلیدهای میانبر رها نشدند؛ دوباره تلاش کنید.");

        var current = _foreground.Capture();
        if (!SameContext(context, current))
            return new FixOutcome(FixOutcomeStatus.Failed, "پنجره فعال تغییر کرد؛ اصلاح لغو شد.");

        if (_sensitive.IsPasswordField(current.WindowHandle))
            return new FixOutcome(FixOutcomeStatus.PasswordBlocked, "فیلد فعال حساس است.");

        bool applied;
        if (settings.SelectionReplacement == ReplacementMethod.ClipboardPaste)
        {
            var snapshot = selection.Snapshot ?? _clipboard.Capture();
            uint sequence = _clipboard.SetText(converted);
            applied = sequence != 0 && _injection.SendCtrlV();
            if (applied)
            {
                if (settings.RestoreClipboard)
                    _clipboard.ScheduleRestore(snapshot, sequence, 650);
            }
            else
            {
                if (sequence != 0) _clipboard.RestoreIfUnchanged(snapshot, sequence);
                applied = _injection.SendUnicodeText(converted);
            }
        }
        else
        {
            applied = _injection.SendUnicodeText(converted);
        }

        if (!applied)
            return new FixOutcome(FixOutcomeStatus.Failed, "ارسال متن به برنامه فعال ناموفق بود.");

        _buffer.Reset();
        SwitchLayoutIfNeeded(settings, context, direction);

        var record = new FixRecord(
            FixTargetKind.Selection,
            original,
            converted,
            null,
            context.WindowHandle,
            context.ProcessId,
            _buffer.InputSequence,
            DateTime.UtcNow,
            source == FixSource.Auto);
        LastRecord = record;

        var outcome = new FixOutcome(
            FixOutcomeStatus.Success,
            "متن انتخاب‌شده اصلاح شد.",
            record,
            direction,
            FixTargetKind.Selection);
        FixApplied?.Invoke(this, outcome);
        return outcome;
    }

    public void ClearLastRecord() => LastRecord = null;

    private bool HasRecentBuffer(ForegroundContext context, AppSettings settings, out TypingSegment? segment)
    {
        segment = null;
        if (!_buffer.IsContext(context.WindowHandle, context.ProcessId)) return false;
        if (DateTime.UtcNow - _buffer.LastInputUtc > TimeSpan.FromMinutes(2)) return false;
        var unit = context.IsTerminal ? TextUnit.Line : settings.LastTextUnit;
        segment = _buffer.GetLastSegment(unit);
        return segment is not null;
    }

    private static FixOutcome? CheckContext(ForegroundContext context, AppSettings settings)
    {
        if (!context.IsValid)
            return new FixOutcome(FixOutcomeStatus.NoText, "پنجره فعالی پیدا نشد.");

        if (context.IsSelf)
            return new FixOutcome(FixOutcomeStatus.Excluded, "پنجره KeyFix بررسی نمی‌شود.");

        if (settings.IsExcludedProcess(context.ProcessName))
            return new FixOutcome(FixOutcomeStatus.Excluded, "این برنامه در فهرست مستثناها است.");

        if (context.IsElevated && !ForegroundContextService.IsProcessElevated(Environment.ProcessId))
            return new FixOutcome(
                FixOutcomeStatus.AdminRequired,
                "برنامه فعال با دسترسی Administrator اجرا شده است. برای اصلاح در آن، KeyFix را نیز به‌عنوان مدیر اجرا کنید.");

        return null;
    }

    private void SwitchLayoutIfNeeded(AppSettings settings, ForegroundContext context, LayoutDirection direction)
    {
        if (!settings.SwitchLayoutAfterFix) return;
        var target = direction == LayoutDirection.EnglishToPersian
            ? _conversion.Pair.Persian
            : _conversion.Pair.English;
        _layoutSwitch.TrySwitch(context, target);
    }

    private static LayoutDirection ResolveDirection(FixSource source, string text) =>
        source switch
        {
            FixSource.ForcePersian => LayoutDirection.EnglishToPersian,
            FixSource.ForceEnglish => LayoutDirection.PersianToEnglish,
            _ => DirectionDetector.Detect(text).Direction
        };

    private static bool SameContext(ForegroundContext a, ForegroundContext b) =>
        a.WindowHandle == b.WindowHandle && a.ProcessId == b.ProcessId && b.IsValid;

    private static bool HasNewLine(string text) =>
        text.Contains('\n') || text.Contains('\r');
}
