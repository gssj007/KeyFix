using System.Media;
using System.Reflection;
using System.Windows.Threading;
using KeyFix.App.Native;
using KeyFix.App.Platform;
using KeyFix.App.Services;
using KeyFix.Core.Buffers;
using KeyFix.Core.Detection;
using KeyFix.Core.Dictionaries;
using KeyFix.Core.Keyboard;
using KeyFix.Core.Models;
using KeyFix.Core.Settings;
using KeyFix.Core.Text;

namespace KeyFix.App;

public sealed record LastFixInfo(
    string Before,
    string After,
    LayoutDirection Direction,
    FixTargetKind TargetKind,
    DateTime Timestamp,
    bool WasAuto)
{
    public string DirectionText => Direction switch
    {
        LayoutDirection.PersianToEnglish => "فارسی به انگلیسی",
        LayoutDirection.EnglishToPersian => "انگلیسی به فارسی",
        _ => "خودکار"
    };
}

public sealed record LayoutChoice(int LanguageId, string LayoutId, string DisplayName, bool IsPersian)
{
    public override string ToString() => DisplayName;
}

public sealed record SettingsApplyResult(bool Success, IReadOnlyList<string> Errors);

/// <summary>
/// Application controller: owns settings, hooks, hotkeys, tray, auto-detection and fixes.
/// Everything here stays in memory; only settings are written to disk.
/// </summary>
public sealed class KeyFixController : IDisposable
{
    private readonly SettingsService _settingsService;
    private readonly AutostartService _autostart;
    private readonly AppLogger _logger;
    private readonly WindowsLayoutProvider _layoutProvider;
    private readonly LayoutConversionService _conversion;
    private readonly DictionaryStore _dictionaries = new();
    private readonly TypingBuffer _buffer = new();
    private readonly ForegroundContextService _foreground = new();
    private readonly SensitiveContextService _sensitive = new();
    private readonly ClipboardService _clipboard = new();
    private readonly TextInjectionService _injection = new();
    private readonly SelectionService _selection;
    private readonly FixService _fix;
    private readonly UndoService _undo;
    private readonly GlobalInputHooks _hooks = new();
    private readonly HotkeyManager _hotkeys;
    private readonly TrayService _tray;
    private readonly ISuggestionPresenter _suggestions;
    private readonly DispatcherTimer _autoTimer;
    private readonly object _stateLock = new();
    private AppSettings _settings;
    private AutoFixAnalyzer _analyzer;
    private LastFixInfo? _lastFix;
    private IReadOnlyList<string> _hotkeyErrors = Array.Empty<string>();
    private IntPtr _lastForegroundWindow;
    private ForegroundContext _lastForeground = ForegroundContext.Empty;
    private bool _passwordContext;
    private DateTime _lastPasswordStyleCheck = DateTime.MinValue;
    private DateTime _lastAutoFix = DateTime.MinValue;
    private string? _lastAlertedToken;
    private DateTime _lastAlertUtc = DateTime.MinValue;
    private bool _disposed;
    private bool _initialized;

    public KeyFixController(
        SettingsService settingsService,
        AutostartService autostart,
        AppLogger logger,
        ISuggestionPresenter suggestions)
    {
        _settingsService = settingsService;
        _autostart = autostart;
        _logger = logger;
        _suggestions = suggestions;

        _settings = _settingsService.Load();
        _layoutProvider = WindowsLayoutProvider.Create();
        _conversion = new LayoutConversionService(_layoutProvider);
        _conversion.Reload(_settings.PersianLayoutId, _settings.EnglishLayoutId);
        _analyzer = new AutoFixAnalyzer(_conversion.Pair, _dictionaries);

        _selection = new SelectionService(_clipboard, _injection, _sensitive);
        _fix = new FixService(
            _buffer, _conversion, _foreground, _selection, _injection, _clipboard,
            new LayoutSwitchService(), _sensitive);
        _undo = new UndoService(_fix, _buffer, _injection, _foreground);
        _hotkeys = new HotkeyManager();
        _tray = new TrayService();

        _autoTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(520)
        };
        _autoTimer.Tick += AutoTimerOnTick;

        _fix.FixApplied += (_, outcome) => OnFixApplied(outcome, automatic: outcome.Record?.WasAutoFix == true);
        _hooks.AcceptInjectedInput =
            string.Equals(Environment.GetEnvironmentVariable("KEYFIX_ACCEPT_INJECTED_INPUT"), "1",
                StringComparison.Ordinal);
        _hooks.KeyDown += OnKeyDown;
        _hooks.MouseClick += OnMouseClick;
        _hotkeys.HotkeyPressed += OnHotkeyPressed;
        _tray.ToggleRequested += (_, _) => SetEnabled(!Enabled);
        _tray.QuickFixRequested += (_, _) => _ = RunFixAsync(FixSource.Smart);
        _tray.OpenRequested += (_, _) => ShowMainRequested?.Invoke(this, EventArgs.Empty);
        _tray.SettingsRequested += (_, _) => ShowSettingsRequested?.Invoke(this, EventArgs.Empty);
        _tray.LastFixRequested += (_, _) => ShowMainRequested?.Invoke(this, EventArgs.Empty);
        _tray.RunAsAdminRequested += (_, _) => RunAsAdminRequested?.Invoke(this, EventArgs.Empty);
        _tray.ExitRequested += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);
    }

    public AppSettings Settings => _settings;
    public bool Enabled => _settings.Enabled;
    public bool IsFirstRun { get; private set; }
    public LastFixInfo? LastFix => _lastFix;
    public IReadOnlyList<KeyboardLayout> InstalledLayouts => _conversion.InstalledLayouts;
    public LayoutPair LayoutPair => _conversion.Pair;
    public LayoutConversionService Conversion => _conversion;
    public ClipboardService Clipboard => _clipboard;
    public TypingBuffer Buffer => _buffer;
    public AppLogger Logger => _logger;
    public string SettingsPath => _settingsService.SettingsPath;
    public IReadOnlyList<string> HotkeyErrors => _hotkeyErrors;
    public string Version => Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";
    public bool HooksRunning => _hooks.IsRunning;
    public bool DictionariesReady => _dictionaries.IsLoaded;
    public int DictionaryWordCount =>
        _dictionaries.IsLoaded ? _dictionaries.Persian.Count + _dictionaries.English.Count : 0;

    public event EventHandler? StateChanged;
    public event EventHandler? LastFixChanged;
    public event EventHandler? ShowMainRequested;
    public event EventHandler? ShowSettingsRequested;
    public event EventHandler? RunAsAdminRequested;
    public event EventHandler? ExitRequested;

    public void Initialize()
    {
        if (_initialized) return;
        _initialized = true;

        try
        {
            IsFirstRun = !_settingsService.Exists;

            // Keep the registry and settings in sync. If an installer (or the user) added the
            // startup key, reflect it; if the setting is on, make sure the key exists.
            bool registryAutostart = _autostart.IsEnabled();
            if (_settings.Autostart) _autostart.SetEnabled(true);
            else if (registryAutostart) _settings.Autostart = true;

            if (IsFirstRun || _settings.Autostart != registryAutostart)
                _settingsService.Save(_settings);
        }
        catch (Exception ex)
        {
            _logger.Error("Could not initialize settings/autostart.", ex);
        }

        _tray.UpdateState(Enabled);
        if (!string.IsNullOrWhiteSpace(_settingsService.LastWarning) && _settings.NotificationsEnabled)
            _tray.ShowWarning("KeyFix", _settingsService.LastWarning);

        if (Enabled)
            StartEngine();
        else
            _logger.Info("KeyFix started disabled.");

        if (_settings.AutoFixMode != AutoFixMode.Off)
            EnsureDictionariesLoaded();

        if (IsFirstRun && _settings.NotificationsEnabled)
        {
            _tray.ShowInfo(
                "KeyFix در حال اجرا است",
                $"در سینی سیستم قرار گرفتم. برای اصلاح، متن را انتخاب کنید یا تایپ کنید و {_settings.SmartFixGesture} را بزنید.");
        }

        _logger.Info($"KeyFix {Version} initialized. Enabled={Enabled}. Persian={_conversion.Pair.Persian}. English={_conversion.Pair.English}.");
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private bool _dictionaryLoadStarted;

    public void EnsureDictionariesLoaded()
    {
        if (_dictionaryLoadStarted || _dictionaries.IsLoaded) return;
        _dictionaryLoadStarted = true;
        _ = LoadDictionariesAsync();
    }

    private async Task LoadDictionariesAsync()
    {
        try
        {
            await _dictionaries.EnsureLoadedAsync().ConfigureAwait(false);
            _logger.Info($"Dictionaries loaded ({_dictionaries.Persian.Count} fa, {_dictionaries.English.Count} en).");
            _ = System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => StateChanged?.Invoke(this, EventArgs.Empty));
        }
        catch (Exception ex)
        {
            _logger.Error("Dictionary load failed; auto-detection disabled.", ex);
            _dictionaryLoadStarted = false;
        }
    }

    private void StartEngine()
    {
        try
        {
            _hooks.Start();
        }
        catch (Exception ex)
        {
            _logger.Error("Keyboard hook failed.", ex);
            _tray.ShowError("KeyFix", "نصب قلاب صفحه‌کلید ناموفق بود؛ برنامه غیرفعال شد.");
            _settings.Enabled = false;
            try { _settingsService.Save(_settings); } catch { }
            return;
        }

        _hotkeyErrors = RegisterHotkeys(_settings);
        if (_hotkeyErrors.Count > 0)
        {
            _logger.Warn($"Hotkey registration issues: {string.Join(" | ", _hotkeyErrors)}");
            if (_settings.NotificationsEnabled)
                _tray.ShowWarning("میانبرهای KeyFix", _hotkeyErrors[0]);
        }
    }

    private void StopEngine()
    {
        _autoTimer.Stop();
        _hooks.Stop();
        _hotkeys.UnregisterAll();
        _buffer.Reset();
        _suggestions.Hide();
    }

    private IReadOnlyList<string> RegisterHotkeys(AppSettings settings)
    {
        return _hotkeys.TryApply(settings, out var errors) ? Array.Empty<string>() : errors;
    }

    public void SetEnabled(bool enabled)
    {
        if (_disposed || _settings.Enabled == enabled) return;

        _settings.Enabled = enabled;
        if (enabled)
        {
            StartEngine();
            if (!_settings.Enabled) // hook installation failed and reverted
            {
                _tray.UpdateState(false);
                StateChanged?.Invoke(this, EventArgs.Empty);
                return;
            }
        }
        else
        {
            StopEngine();
        }

        try { _settingsService.Save(_settings); }
        catch (Exception ex) { _logger.Error("Could not save enabled state.", ex); }

        _tray.UpdateState(enabled);
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task<SettingsApplyResult> ApplySettingsAsync(AppSettings candidate)
    {
        candidate = candidate.Clone();
        candidate.Normalize();
        candidate.Enabled = _settings.Enabled;

        var previous = _settings.Clone();
        bool layoutChanged = candidate.PersianLayoutId != previous.PersianLayoutId ||
                             candidate.EnglishLayoutId != previous.EnglishLayoutId;

        if (_settings.Enabled)
        {
            if (!_hotkeys.TryApply(candidate, out var errors))
            {
                _hotkeys.TryApply(previous, out _);
                return new SettingsApplyResult(false, errors);
            }
        }

        try
        {
            if (layoutChanged)
            {
                _conversion.Reload(candidate.PersianLayoutId, candidate.EnglishLayoutId);
                _analyzer = new AutoFixAnalyzer(_conversion.Pair, _dictionaries);
            }

            _settingsService.Save(candidate);
            _settings = candidate;
            if (_settings.AutoFixMode != AutoFixMode.Off) EnsureDictionariesLoaded();

            if (!_autostart.SetEnabled(candidate.Autostart))
            {
                // Not fatal: save remains valid, but tell the user.
                var warning = new[] { "ثبت اجرای خودکار در ویندوز ناموفق بود." };
                _hotkeyErrors = Array.Empty<string>();
                _tray.UpdateState(Enabled);
                StateChanged?.Invoke(this, EventArgs.Empty);
                return new SettingsApplyResult(true, warning);
            }

            if (!_settings.Enabled) _hotkeys.UnregisterAll();
            _hotkeyErrors = Array.Empty<string>();
            _autoTimer.Stop();
            _suggestions.Hide();
            _tray.UpdateState(Enabled);
            StateChanged?.Invoke(this, EventArgs.Empty);
            return new SettingsApplyResult(true, Array.Empty<string>());
        }
        catch (Exception ex)
        {
            _logger.Error("Applying settings failed.", ex);
            _settings = previous;
            if (_settings.Enabled) _hotkeys.TryApply(previous, out _);
            if (layoutChanged)
            {
                _conversion.Reload(previous.PersianLayoutId, previous.EnglishLayoutId);
                _analyzer = new AutoFixAnalyzer(_conversion.Pair, _dictionaries);
            }

            return new SettingsApplyResult(false, new[] { "ذخیره تنظیمات ناموفق بود." });
        }
    }

    public async Task RunFixAsync(FixSource source)
    {
        if (_disposed || !_settings.Enabled) return;
        _suggestions.Hide();
        _autoTimer.Stop();

        var outcome = await _fix.ApplyManualAsync(source, _settings).ConfigureAwait(true);
        await NotifyOutcomeAsync(outcome, automatic: false).ConfigureAwait(true);
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task UndoAsync()
    {
        if (_disposed) return;
        var outcome = await _undo.TryUndoAsync(_settings).ConfigureAwait(true);
        if (outcome.Success)
        {
            _lastFix = null;
            LastFixChanged?.Invoke(this, EventArgs.Empty);
            if (_settings.NotificationsEnabled) _tray.ShowInfo("KeyFix", outcome.Message);
        }
        else if (outcome.Status is FixOutcomeStatus.Failed or FixOutcomeStatus.AdminRequired)
        {
            if (_settings.NotificationsEnabled) _tray.ShowWarning("KeyFix", outcome.Message);
        }

        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task ApplySuggestionAsync(AutoFixSuggestion suggestion, long bufferRevision)
    {
        if (_disposed || !_settings.Enabled) return;
        _suggestions.Hide();
        _autoTimer.Stop();

        var outcome = await _fix.ApplySuggestionAsync(suggestion, _settings, bufferRevision).ConfigureAwait(true);
        await NotifyOutcomeAsync(outcome, automatic: true).ConfigureAwait(true);
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private async Task NotifyOutcomeAsync(FixOutcome outcome, bool automatic)
    {
        switch (outcome.Status)
        {
            case FixOutcomeStatus.Success:
                if (_settings.NotificationsEnabled && !automatic)
                    _tray.ShowInfo("KeyFix", outcome.Message);
                break;
            case FixOutcomeStatus.MixedScript:
            case FixOutcomeStatus.AdminRequired:
            case FixOutcomeStatus.PasswordBlocked:
            case FixOutcomeStatus.Failed:
                if (_settings.NotificationsEnabled && !automatic)
                    _tray.ShowWarning("KeyFix", outcome.Message);
                break;
            case FixOutcomeStatus.AlreadyCorrect:
                if (_settings.NotificationsEnabled && !automatic)
                    _tray.ShowInfo("KeyFix", outcome.Message);
                break;
        }

        await Task.CompletedTask;
    }

    private void OnFixApplied(FixOutcome outcome, bool automatic)
    {
        if (!outcome.Success || outcome.Record is null) return;

        _lastFix = new LastFixInfo(
            outcome.Record.Before,
            outcome.Record.After,
            outcome.Direction,
            outcome.Record.TargetKind,
            DateTime.Now,
            automatic);
        LastFixChanged?.Invoke(this, EventArgs.Empty);
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnHotkeyPressed(object? sender, HotkeyAction action)
    {
        if (!_settings.Enabled) return;
        try
        {
            if (action == HotkeyAction.Undo)
            {
                _ = UndoAsync();
                return;
            }

            var source = action switch
            {
                HotkeyAction.ForcePersian => FixSource.ForcePersian,
                HotkeyAction.ForceEnglish => FixSource.ForceEnglish,
                _ => FixSource.Smart
            };
            _ = RunFixAsync(source);
        }
        catch (Exception ex)
        {
            _logger.Error("Hotkey handler failed.", ex);
        }
    }

    private void OnKeyDown(object? sender, GlobalKeyDownEventArgs e)
    {
        if (!_settings.Enabled || _disposed) return;

        try
        {
            var context = GetContextForInput();
            if (!context.IsValid || context.IsSelf || _settings.IsExcludedProcess(context.ProcessName))
            {
                _buffer.Reset();
                return;
            }

            _buffer.SetContext(context.WindowHandle, context.ProcessId);
            _suggestions.Hide();

            if (_passwordContext)
            {
                _buffer.Reset();
                return;
            }

            bool ctrl = TextInjectionService.IsDown(NativeMethods.VK_CONTROL);
            bool alt = TextInjectionService.IsDown(NativeMethods.VK_MENU);
            bool win = TextInjectionService.IsDown(NativeMethods.VK_LWIN) || TextInjectionService.IsDown(NativeMethods.VK_RWIN);

            // Immediate Backspace undo for an automatic fix.
            if (e.VirtualKey == NativeMethods.VK_BACK && alt == false && ctrl == false && win == false &&
                _undo.IsUndoArmedForBackspace(_settings))
            {
                e.Handled = true;
                _ = UndoAsync();
                return;
            }

            if (IsNavigationKey(e.VirtualKey))
            {
                _buffer.ResetForNavigation();
                _autoTimer.Stop();
                if (e.VirtualKey is NativeMethods.VK_TAB or NativeMethods.VK_ESCAPE)
                {
                    _passwordContext = false;
                    _lastPasswordStyleCheck = DateTime.MinValue;
                    _sensitive.InvalidateCache();
                }
                return;
            }

            if (ctrl || alt || win)
            {
                if (ctrl && e.VirtualKey is NativeMethods.VK_V or 0x41 or 0x58 or 0x5A or 0x59)
                {
                    // Paste, Select All, Cut, Undo/Redo change the buffer in ways KeyFix cannot track.
                    _buffer.ResetForNavigation();
                    _autoTimer.Stop();
                }
                else if (ctrl && e.VirtualKey is NativeMethods.VK_BACK or NativeMethods.VK_DELETE)
                {
                    _buffer.ResetForNavigation();
                    _autoTimer.Stop();
                }
                return;
            }

            if (e.VirtualKey == NativeMethods.VK_BACK)
            {
                _buffer.Backspace();
                ScheduleAutoEvaluation();
                return;
            }

            var hkl = NativeMethods.GetKeyboardLayout(
                NativeMethods.GetWindowThreadProcessId(context.WindowHandle, out _));
            var layout = _layoutProvider.Resolve(hkl);
            bool shift = TextInjectionService.IsDown(NativeMethods.VK_SHIFT);
            bool caps = (NativeMethods.GetKeyState(NativeMethods.VK_CAPITAL) & 1) != 0;
            char? character = layout.GetCharacter((byte)e.ScanCode, shift, caps);
            if (character is null) return;

            _buffer.Append(character.Value, hkl, layout.LanguageId);
            ScheduleAutoEvaluation();
        }
        catch (Exception ex)
        {
            _logger.Error("Key tracking failed.", ex);
            try { _buffer.Reset(); } catch { }
        }
    }

    private ForegroundContext GetContextForInput()
    {
        IntPtr hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == _lastForegroundWindow && _lastForeground.IsValid)
        {
            if (DateTime.UtcNow - _lastPasswordStyleCheck > TimeSpan.FromMilliseconds(700))
            {
                _lastPasswordStyleCheck = DateTime.UtcNow;
                if (!_passwordContext && SensitiveContextService.FocusedEditHasPasswordStyle(hwnd))
                {
                    _passwordContext = true;
                    _buffer.Reset();
                }
            }

            return _lastForeground;
        }

        _lastForegroundWindow = hwnd;
        _lastForeground = _foreground.Capture();
        _lastPasswordStyleCheck = DateTime.UtcNow;
        _passwordContext = false;
        _sensitive.InvalidateCache();
        if (_lastForeground.IsValid && !_lastForeground.IsSelf)
        {
            _passwordContext = _sensitive.IsPasswordField(hwnd) ||
                               SensitiveContextService.FocusedEditHasPasswordStyle(hwnd);
            if (_passwordContext) _buffer.Reset();
        }

        return _lastForeground;
    }

    private void OnMouseClick(object? sender, EventArgs e)
    {
        if (!_settings.Enabled) return;
        try
        {
            // Ignore clicks on KeyFix's own suggestion/main window; otherwise clear stale buffer.
            if (IsClickOnOwnProcess())
                return;

            _buffer.ResetForNavigation();
            _autoTimer.Stop();
            _passwordContext = false;
            _lastPasswordStyleCheck = DateTime.MinValue;
            _sensitive.InvalidateCache();
            _suggestions.Hide();
        }
        catch
        {
            // ignored
        }
    }

    private static bool IsClickOnOwnProcess()
    {
        try
        {
            if (!NativeMethods.GetCursorPos(out var point)) return false;
            var hwnd = NativeMethods.WindowFromPoint(point);
            if (hwnd == IntPtr.Zero) return false;
            hwnd = NativeMethods.GetAncestor(hwnd, NativeMethods.GA_ROOT);
            NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
            return pid == Environment.ProcessId;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsNavigationKey(int vk) => vk is
        NativeMethods.VK_RETURN or NativeMethods.VK_TAB or NativeMethods.VK_ESCAPE or
        NativeMethods.VK_HOME or NativeMethods.VK_END or NativeMethods.VK_PRIOR or NativeMethods.VK_NEXT or
        NativeMethods.VK_LEFT or NativeMethods.VK_RIGHT or NativeMethods.VK_UP or NativeMethods.VK_DOWN or
        NativeMethods.VK_DELETE;

    private void ScheduleAutoEvaluation()
    {
        if (_settings.AutoFixMode == AutoFixMode.Off) return;
        _autoTimer.Stop();
        _autoTimer.Start();
    }

    private void AutoTimerOnTick(object? sender, EventArgs e)
    {
        _autoTimer.Stop();
        if (!_settings.Enabled || _settings.AutoFixMode == AutoFixMode.Off) return;
        _ = EvaluateAutoAsync();
    }

    private async Task EvaluateAutoAsync()
    {
        try
        {
            if (!_dictionaries.IsLoaded) return;
            var context = _foreground.Capture();
            if (!context.IsValid || context.IsSelf || _settings.IsExcludedProcess(context.ProcessName)) return;
            if (!_buffer.IsContext(context.WindowHandle, context.ProcessId)) return;
            if (DateTime.UtcNow - _buffer.LastInputUtc > TimeSpan.FromSeconds(3)) return;
            if (_passwordContext || _sensitive.IsPasswordField(context.WindowHandle)) return;

            string text = _buffer.Text;
            if (text.Length < 3) return;
            char last = text[^1];
            bool boundary = char.IsWhiteSpace(last) || last is '.' or ',' or '!' or '?' or ';' or ':' or '،' or '؛' or '؟';
            if (!boundary) return;

            var segment = _buffer.GetLastSegment(TextUnit.Word);
            if (segment is null) return;

            var layout = _layoutProvider.Resolve(_buffer.LastLayoutHandle);
            if (layout.LanguageKind == LanguageKind.Unknown) return;

            var suggestion = _analyzer.Analyze(segment.Core, layout.LanguageKind, _settings.IgnoredWords);
            if (suggestion is null) return;

            if (_settings.AutoFixMode == AutoFixMode.AlertOnly)
            {
                if (_lastAlertedToken == suggestion.OriginalToken &&
                    DateTime.UtcNow - _lastAlertUtc < TimeSpan.FromSeconds(8)) return;
                _lastAlertedToken = suggestion.OriginalToken;
                _lastAlertUtc = DateTime.UtcNow;
                if (_settings.NotificationsEnabled)
                    _tray.ShowWarning(
                        "چیدمان مشکوک",
                        $"به نظر می‌رسد چیدمان کیبورد اشتباه است. برای اصلاح {_settings.SmartFixGesture} را بزنید.");
                PlayAlertSound();
                return;
            }

            if (_settings.AutoFixMode == AutoFixMode.Suggest)
            {
                _suggestions.Show(suggestion, _buffer.Revision, ApplySuggestionAsync);
                PlayAlertSound();
                return;
            }

            if (_settings.AutoFixMode == AutoFixMode.AutoFix &&
                suggestion.Confidence >= _settings.AutoFixConfidence &&
                DateTime.UtcNow - _lastAutoFix > TimeSpan.FromMilliseconds(1400))
            {
                long revision = _buffer.Revision;
                _lastAutoFix = DateTime.UtcNow;
                var outcome = await _fix.ApplySuggestionAsync(suggestion, _settings, revision).ConfigureAwait(true);
                if (outcome.Success)
                    await NotifyOutcomeAsync(outcome, automatic: true).ConfigureAwait(true);
            }
        }
        catch (Exception ex)
        {
            _logger.Error("Auto-detection failed.", ex);
        }
    }

    private void PlayAlertSound()
    {
        if (!_settings.SoundEnabled) return;
        try { SystemSounds.Exclamation.Play(); }
        catch { /* ignored */ }
    }

    public IReadOnlyList<LayoutChoice> GetLayoutChoices()
    {
        return _conversion.InstalledLayouts
            .Where(l => l.IsPersian || l.IsEnglish)
            .Select(l => new LayoutChoice(l.LanguageId, $"{l.LanguageId:X8}", l.DisplayName, l.IsPersian))
            .DistinctBy(l => l.LanguageId)
            .OrderBy(l => l.IsPersian ? 0 : 1)
            .ThenBy(l => l.DisplayName)
            .ToList();
    }

    public string GetActiveLayoutName()
    {
        try
        {
            var context = _foreground.Capture();
            if (!context.IsValid) return "نامشخص";
            var hkl = NativeMethods.GetKeyboardLayout(
                NativeMethods.GetWindowThreadProcessId(context.WindowHandle, out _));
            return _layoutProvider.Resolve(hkl).DisplayName;
        }
        catch
        {
            return "نامشخص";
        }
    }

    public void ShowBalloon(string title, string message, bool warning = true)
    {
        if (!_settings.NotificationsEnabled) return;
        if (warning) _tray.ShowWarning(title, message);
        else _tray.ShowInfo(title, message);
    }

    public string BuildDiagnostics()
    {
        var lines = new List<string>
        {
            $"KeyFix {Version}",
            $"فعال: {(Enabled ? "بله" : "خیر")}",
            $"قلاب صفحه‌کلید: {(HooksRunning ? "فعال" : "غیرفعال")}",
            $"دیکشنری: {(DictionariesReady ? $"{DictionaryWordCount:N0} واژه" : _dictionaryLoadStarted ? "در حال بارگذاری" : "بارگذاری نشده (تشخیص خودکار خاموش است)")}",
            $"چیدمان فارسی: {_conversion.Pair.Persian}",
            $"چیدمان انگلیسی: {_conversion.Pair.English}",
            $"میانبر اصلاح: {_settings.SmartFixGesture}",
            $"میانبر بازگشت: {_settings.UndoGesture}",
            $"حالت تشخیص: {_settings.AutoFixMode}",
            $"مسیر تنظیمات: {_settingsService.SettingsPath}",
            $"فایل گزارش: {_logger.LogPath}"
        };
        if (_hotkeyErrors.Count > 0)
            lines.Add("خطاهای میانبر: " + string.Join(" | ", _hotkeyErrors));
        return string.Join(Environment.NewLine, lines);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _autoTimer.Stop(); } catch { }
        try { _suggestions.Hide(); } catch { }
        try { _hooks.Dispose(); } catch { }
        try { _hotkeys.Dispose(); } catch { }
        try { _tray.Dispose(); } catch { }
        try { _clipboard.Dispose(); } catch { }
    }
}

/// <summary>Presented by the UI layer (non-activating suggestion toast).</summary>
public interface ISuggestionPresenter
{
    void Show(
        KeyFix.Core.Detection.AutoFixSuggestion suggestion,
        long bufferRevision,
        Func<KeyFix.Core.Detection.AutoFixSuggestion, long, Task> apply);

    void Hide();
}
