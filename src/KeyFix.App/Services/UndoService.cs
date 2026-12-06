using KeyFix.App.Platform;
using KeyFix.Core.Buffers;
using KeyFix.Core.Models;
using KeyFix.Core.Settings;
using KeyFix.Core.Text;

namespace KeyFix.App.Services;

/// <summary>
/// Undo is intentionally conservative: it refuses if any physical key or click happened after the
/// fix, or if the foreground window changed, so newly typed text can never be deleted.
/// </summary>
public sealed class UndoService
{
    private readonly FixService _fix;
    private readonly TypingBuffer _buffer;
    private readonly TextInjectionService _injection;
    private readonly ForegroundContextService _foreground;

    public UndoService(
        FixService fix,
        TypingBuffer buffer,
        TextInjectionService injection,
        ForegroundContextService foreground)
    {
        _fix = fix;
        _buffer = buffer;
        _injection = injection;
        _foreground = foreground;
    }

    public bool IsUndoArmedForBackspace(AppSettings settings)
    {
        var record = _fix.LastRecord;
        if (record is null || !record.WasAutoFix || !settings.AutoUndoOnBackspace) return false;
        if (DateTime.UtcNow - record.TimestampUtc > TimeSpan.FromSeconds(3)) return false;
        if (_buffer.InputSequence != record.InputSequence) return false;

        var context = _foreground.Capture();
        return context.WindowHandle == record.WindowHandle && context.ProcessId == record.ProcessId;
    }

    public async Task<FixOutcome> TryUndoAsync(AppSettings settings)
    {
        var record = _fix.LastRecord;
        if (record is null)
            return new FixOutcome(FixOutcomeStatus.NoText, "اصلاحی برای بازگردانی وجود ندارد.");

        if (DateTime.UtcNow - record.TimestampUtc > TimeSpan.FromSeconds(settings.UndoWindowSeconds))
        {
            _fix.ClearLastRecord();
            return new FixOutcome(FixOutcomeStatus.Failed, "زمان بازگشت این اصلاح گذشته است.");
        }

        var context = _foreground.Capture();
        if (context.WindowHandle != record.WindowHandle || context.ProcessId != record.ProcessId)
            return new FixOutcome(FixOutcomeStatus.Failed, "پنجره فعال تغییر کرده است؛ برای جلوگیری از حذف متن جدید، بازگشت انجام نشد.");

        if (_buffer.InputSequence != record.InputSequence)
            return new FixOutcome(FixOutcomeStatus.Failed, "پس از اصلاح، ورودی جدیدی ثبت شده است؛ بازگشت انجام نشد.");

        if (record.TargetKind == FixTargetKind.TypedBuffer &&
            !_buffer.Text.EndsWith(record.After, StringComparison.Ordinal))
        {
            return new FixOutcome(FixOutcomeStatus.Failed, "متن فعلی با آخرین اصلاح هم‌خوان نیست؛ بازگشت انجام نشد.");
        }

        if (context.IsElevated && !ForegroundContextService.IsProcessElevated(Environment.ProcessId))
            return new FixOutcome(FixOutcomeStatus.AdminRequired, "برای بازگشت در برنامه Administrator باید KeyFix را به‌عنوان مدیر اجرا کنید.");

        if (!await _injection.WaitForModifiersReleasedAsync().ConfigureAwait(true))
            return new FixOutcome(FixOutcomeStatus.Failed, "کلیدهای میانبر رها نشدند؛ دوباره تلاش کنید.");

        var current = _foreground.Capture();
        if (current.WindowHandle != record.WindowHandle || current.ProcessId != record.ProcessId ||
            _buffer.InputSequence != record.InputSequence)
        {
            return new FixOutcome(FixOutcomeStatus.Failed, "وضعیت پنجره تغییر کرد؛ بازگشت لغو شد.");
        }

        int deleteCount = PersianText.CountTextElements(record.After);
        if (!_injection.SendTextWithBackspaces(deleteCount, record.Before))
            return new FixOutcome(FixOutcomeStatus.Failed, "بازگردانی متن ناموفق بود.");

        _buffer.Reset();
        _fix.ClearLastRecord();
        return new FixOutcome(FixOutcomeStatus.Success, "آخرین اصلاح بازگردانی شد.");
    }
}
