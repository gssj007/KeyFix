using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using KeyFix.App.Services;
using KeyFix.Core.Models;

namespace KeyFix.App.UI;

public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }
}

public sealed class RelayCommand : ICommand
{
    private readonly Action _execute;
    private readonly Func<bool>? _canExecute;

    public RelayCommand(Action execute, Func<bool>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => _canExecute?.Invoke() ?? true;

    public void Execute(object? parameter) => _execute();

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly KeyFixController _controller;
    private bool _isEnabled;
    private string _statusTitle = string.Empty;
    private string _statusSubtitle = string.Empty;
    private string _modeText = string.Empty;
    private string _modeDescription = string.Empty;
    private string _languagesText = string.Empty;
    private string _hotkeyText = string.Empty;
    private string _activeLayout = string.Empty;
    private string _lastFixBefore = string.Empty;
    private string _lastFixAfter = string.Empty;
    private string _lastFixMeta = string.Empty;
    private string _lastFixTime = string.Empty;
    private bool _hasLastFix;
    private bool _isBusy;

    public MainViewModel(
        KeyFixController controller,
        Action openSettings,
        Action openTest,
        Action? openAbout = null)
    {
        _controller = controller;
        ToggleCommand = new RelayCommand(Toggle);
        QuickFixCommand = new RelayCommand(() => _ = QuickFixAsync(), () => _isEnabled && !_isBusy);
        UndoCommand = new RelayCommand(() => _ = UndoAsync(), () => _isEnabled);
        SettingsCommand = new RelayCommand(openSettings);
        TestCommand = new RelayCommand(openTest);
        AboutCommand = new RelayCommand(openAbout ?? (() => { }));

        controller.StateChanged += OnControllerChanged;
        controller.LastFixChanged += OnControllerChanged;
        Refresh();
    }

    public KeyFixController Controller => _controller;
    public ICommand ToggleCommand { get; }
    public ICommand QuickFixCommand { get; }
    public ICommand UndoCommand { get; }
    public ICommand SettingsCommand { get; }
    public ICommand TestCommand { get; }
    public ICommand AboutCommand { get; }

    public bool IsEnabled
    {
        get => _isEnabled;
        private set
        {
            if (Set(ref _isEnabled, value))
            {
                OnPropertyChanged(nameof(ToggleLabel));
                OnPropertyChanged(nameof(ToggleHint));
                OnPropertyChanged(nameof(StatusPillText));
                ((RelayCommand)QuickFixCommand).RaiseCanExecuteChanged();
                ((RelayCommand)UndoCommand).RaiseCanExecuteChanged();
            }
        }
    }

    public string StatusTitle { get => _statusTitle; private set => Set(ref _statusTitle, value); }
    public string StatusSubtitle { get => _statusSubtitle; private set => Set(ref _statusSubtitle, value); }
    public string ModeText { get => _modeText; private set => Set(ref _modeText, value); }
    public string ModeDescription { get => _modeDescription; private set => Set(ref _modeDescription, value); }
    public string LanguagesText { get => _languagesText; private set => Set(ref _languagesText, value); }
    public string HotkeyText { get => _hotkeyText; private set => Set(ref _hotkeyText, value); }
    public string ActiveLayout { get => _activeLayout; private set => Set(ref _activeLayout, value); }
    public string LastFixBefore { get => _lastFixBefore; private set => Set(ref _lastFixBefore, value); }
    public string LastFixAfter { get => _lastFixAfter; private set => Set(ref _lastFixAfter, value); }
    public string LastFixMeta { get => _lastFixMeta; private set => Set(ref _lastFixMeta, value); }
    public string LastFixTime { get => _lastFixTime; private set => Set(ref _lastFixTime, value); }
    public bool HasLastFix { get => _hasLastFix; private set { if (Set(ref _hasLastFix, value)) OnPropertyChanged(nameof(HasNoLastFix)); } }
    public bool HasNoLastFix => !_hasLastFix;
    public bool IsBusy { get => _isBusy; private set { if (Set(ref _isBusy, value)) ((RelayCommand)QuickFixCommand).RaiseCanExecuteChanged(); } }

    public string ToggleLabel => IsEnabled ? "روشن" : "خاموش";
    public string ToggleHint => IsEnabled ? "برای توقف موقت کلیک کنید" : "برای فعال‌سازی کلیک کنید";
    public string StatusPillText => IsEnabled ? "فعال" : "غیرفعال";
    public string Version => $"نسخه {_controller.Version}";
    public string PrivacyText => "۱۰۰٪ محلی و آفلاین · بدون آپلود متن · بدون ثبت کلیدها";
    public string SettingsPath => _controller.SettingsPath;
    public string HotkeyHelp => "میانبر پیش‌فرض: Ctrl + Alt + Space";

    private void Toggle()
    {
        _controller.SetEnabled(!_controller.Enabled);
        Refresh();
    }

    private async Task QuickFixAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            await _controller.RunFixAsync(FixSource.Smart);
        }
        finally
        {
            IsBusy = false;
            Refresh();
        }
    }

    private async Task UndoAsync()
    {
        await _controller.UndoAsync();
        Refresh();
    }

    private void OnControllerChanged(object? sender, EventArgs e)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
            dispatcher.BeginInvoke(Refresh);
        else
            Refresh();
    }

    public void Refresh()
    {
        var settings = _controller.Settings;
        IsEnabled = _controller.Enabled;
        StatusTitle = IsEnabled ? "KeyFix فعال است" : "KeyFix خاموش است";
        StatusSubtitle = IsEnabled
            ? "زبان کیبورد را اشتباه انتخاب کردید؟ با یک میانبر اصلاحش کنید."
            : "تا زمانی که روشن نکنید، هیچ کلیدی خوانده نمی‌شود.";
        ModeText = settings.AutoFixMode switch
        {
            AutoFixMode.AlertOnly => "فقط هشدار",
            AutoFixMode.Suggest => "پیشنهاد اصلاح",
            AutoFixMode.AutoFix => "اصلاح خودکار",
            _ => "خاموش"
        };
        ModeDescription = settings.AutoFixMode switch
        {
            AutoFixMode.AlertOnly => "هنگام تشخیص چیدمان اشتباه، فقط اطلاع می‌دهد.",
            AutoFixMode.Suggest => "کارت پیشنهاد اصلاح نشان داده می‌شود.",
            AutoFixMode.AutoFix => $"با اطمینان بالای {settings.AutoFixConfidence:P0} خودکار اصلاح می‌کند.",
            _ => "تشخیص خودکار غیرفعال است؛ همیشه با میانبر اصلاح کنید."
        };
        LanguagesText = $"{_controller.LayoutPair.Persian.DisplayName} ↔ {_controller.LayoutPair.English.DisplayName}";
        HotkeyText = settings.SmartFixGesture.ToString();
        ActiveLayout = _controller.GetActiveLayoutName();

        if (_controller.LastFix is { } last)
        {
            HasLastFix = true;
            LastFixBefore = last.Before;
            LastFixAfter = last.After;
            LastFixMeta = $"{last.DirectionText} · {(last.TargetKind == FixTargetKind.Selection ? "متن انتخاب‌شده" : "آخرین تایپ")}";
            LastFixTime = last.Timestamp.ToString("HH:mm");
        }
        else
        {
            HasLastFix = false;
            LastFixBefore = string.Empty;
            LastFixAfter = string.Empty;
            LastFixMeta = string.Empty;
            LastFixTime = string.Empty;
        }

        OnPropertyChanged(nameof(Version));
        OnPropertyChanged(nameof(ToggleLabel));
        OnPropertyChanged(nameof(ToggleHint));
        OnPropertyChanged(nameof(StatusPillText));
    }

    public void Dispose()
    {
        _controller.StateChanged -= OnControllerChanged;
        _controller.LastFixChanged -= OnControllerChanged;
    }
}
