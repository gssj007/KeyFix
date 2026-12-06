using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using KeyFix.Core.Models;
using KeyFix.Core.Settings;

namespace KeyFix.App.UI;

public partial class SettingsWindow : Window
{
    private readonly KeyFixController _controller;
    private readonly ObservableCollection<string> _excluded;
    private AppSettings _edited;
    private bool _saving;

    public SettingsWindow(KeyFixController controller)
    {
        _controller = controller;
        _edited = controller.Settings.Clone();
        _excluded = new ObservableCollection<string>(_edited.ExcludedProcesses);
        InitializeComponent();
        LoadSettings();
    }

    private void LoadSettings()
    {
        _edited = _controller.Settings.Clone();
        _excluded.Clear();
        foreach (var process in _edited.ExcludedProcesses) _excluded.Add(process);
        ExcludedList.ItemsSource = _excluded;

        AutostartCheck.IsChecked = _edited.Autostart;
        StartMinimizedCheck.IsChecked = _edited.StartMinimized;
        NotificationsCheck.IsChecked = _edited.NotificationsEnabled;
        SoundCheck.IsChecked = _edited.SoundEnabled;
        SwitchLayoutCheck.IsChecked = _edited.SwitchLayoutAfterFix;
        AutoUndoCheck.IsChecked = _edited.AutoUndoOnBackspace;
        RestoreClipboardCheck.IsChecked = _edited.RestoreClipboard;
        ClipboardFallbackCheck.IsChecked = _edited.AllowClipboardSelectionFallback;
        UndoWindowBox.Text = _edited.UndoWindowSeconds.ToString(CultureInfo.InvariantCulture);

        LastUnitCombo.ItemsSource = new[]
        {
            new UnitOption("آخرین کلمه", TextUnit.Word),
            new UnitOption("آخرین خط", TextUnit.Line)
        };
        LastUnitCombo.SelectedValuePath = nameof(UnitOption.Value);
        LastUnitCombo.SelectedValue = _edited.LastTextUnit;

        ReplacementCombo.ItemsSource = new[]
        {
            new ReplacementOption("تایپ مستقیم Unicode (امن‌تر)", ReplacementMethod.TypeText),
            new ReplacementOption("کلیپ‌بورد و Paste (سازگاری بیشتر)", ReplacementMethod.ClipboardPaste)
        };
        ReplacementCombo.SelectedValuePath = nameof(ReplacementOption.Value);
        ReplacementCombo.SelectedValue = _edited.SelectionReplacement;

        AutoModeCombo.ItemsSource = new[]
        {
            new AutoModeOption("خاموش (پیشنهادی)", AutoFixMode.Off),
            new AutoModeOption("فقط هشدار", AutoFixMode.AlertOnly),
            new AutoModeOption("پیشنهاد اصلاح", AutoFixMode.Suggest),
            new AutoModeOption("اصلاح خودکار", AutoFixMode.AutoFix)
        };
        AutoModeCombo.SelectedValuePath = nameof(AutoModeOption.Value);
        AutoModeCombo.SelectedValue = _edited.AutoFixMode;

        ConfidenceSlider.Value = Math.Round(_edited.AutoFixConfidence * 100);
        UpdateConfidenceLabel();

        SmartHotkeyBox.Gesture = _edited.SmartFixGesture;
        ForcePersianBox.Gesture = _edited.ForcePersianGesture;
        ForceEnglishBox.Gesture = _edited.ForceEnglishGesture;
        UndoHotkeyBox.Gesture = _edited.UndoGesture;

        IgnoredWordsBox.Text = string.Join(Environment.NewLine, _edited.IgnoredWords);

        LoadLayoutChoices();
        UpdateHotkeyConflictText();

        AboutText.Text =
            $"KeyFix نسخه {_controller.Version} — دستیار اصلاح چیدمان کیبورد برای ویندوز ۱۰ و ۱۱.\n" +
            $"دیکشنری محلی: {(_controller.DictionariesReady ? $"{_controller.DictionaryWordCount:N0} واژه" : "با فعال‌سازی تشخیص خودکار بارگذاری می‌شود")}. " +
            "موتور تبدیل از چیدمان‌های واقعی ویندوز استفاده می‌کند.";
    }

    private void LoadLayoutChoices()
    {
        var choices = _controller.GetLayoutChoices().ToList();
        if (!choices.Any(c => c.IsPersian))
            choices.Add(new LayoutChoice(
                _controller.LayoutPair.Persian.LanguageId,
                $"{_controller.LayoutPair.Persian.LanguageId:X8}",
                _controller.LayoutPair.Persian.DisplayName + " (داخلی)",
                true));
        if (!choices.Any(c => !c.IsPersian))
            choices.Add(new LayoutChoice(
                _controller.LayoutPair.English.LanguageId,
                $"{_controller.LayoutPair.English.LanguageId:X8}",
                _controller.LayoutPair.English.DisplayName + " (داخلی)",
                false));

        PersianLayoutCombo.ItemsSource = choices.Where(c => c.IsPersian).ToList();
        PersianLayoutCombo.SelectedValuePath = nameof(LayoutChoice.LanguageId);
        PersianLayoutCombo.SelectedValue = ParseLayoutId(_edited.PersianLayoutId) ?? choices.First(c => c.IsPersian).LanguageId;

        EnglishLayoutCombo.ItemsSource = choices.Where(c => !c.IsPersian).ToList();
        EnglishLayoutCombo.SelectedValuePath = nameof(LayoutChoice.LanguageId);
        EnglishLayoutCombo.SelectedValue = ParseLayoutId(_edited.EnglishLayoutId) ?? choices.First(c => !c.IsPersian).LanguageId;
    }

    private static int? ParseLayoutId(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var text = value.Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) text = text[2..];
        return int.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var parsed)
            ? parsed & 0xFFFF
            : null;
    }

    private void ConfidenceSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (ConfidenceLabel is not null) UpdateConfidenceLabel();
    }

    private void UpdateConfidenceLabel()
    {
        ConfidenceLabel.Text = $"{ConfidenceSlider.Value:0}٪ اطمینان";
    }

    private void Hotkey_GestureChanged(object? sender, EventArgs e)
    {
        UpdateHotkeyConflictText();
    }

    private void UpdateHotkeyConflictText()
    {
        var gestures = new[]
        {
            ("اصلاح هوشمند", SmartHotkeyBox.Gesture),
            ("تبدیل به فارسی", ForcePersianBox.Gesture),
            ("تبدیل به انگلیسی", ForceEnglishBox.Gesture),
            ("بازگشت", UndoHotkeyBox.Gesture)
        };

        var duplicates = gestures
            .Where(g => !g.Item2.IsEmpty)
            .GroupBy(g => g.Item2)
            .Where(g => g.Count() > 1)
            .Select(g => string.Join(" و ", g.Select(x => x.Item1)))
            .ToList();

        if (duplicates.Count > 0)
        {
            HotkeyConflictText.Foreground = (System.Windows.Media.Brush)FindResource("DangerBrush");
            HotkeyConflictText.Text = "میانبر تکراری: " + string.Join(" | ", duplicates);
        }
        else
        {
            HotkeyConflictText.Foreground = (System.Windows.Media.Brush)FindResource("TextSecondaryBrush");
            HotkeyConflictText.Text = "پس از ذخیره، تعارض با برنامه‌های دیگر بررسی و نتیجه گزارش می‌شود.";
        }
    }

    private void AddExcluded_Click(object sender, RoutedEventArgs e)
    {
        var value = ExcludedProcessBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(value)) return;
        AddExcluded(value);
        ExcludedProcessBox.Clear();
    }

    private void AddExcluded(string value)
    {
        var name = Path.GetFileName(value.Trim());
        if (string.IsNullOrWhiteSpace(name)) return;
        if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name += ".exe";
        if (!_excluded.Any(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase)))
            _excluded.Add(name);
    }

    private void BrowseExcluded_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "انتخاب برنامه برای استثنا کردن",
            Filter = "برنامه‌های اجرایی (*.exe)|*.exe",
            CheckFileExists = true,
            Multiselect = false
        };
        if (dialog.ShowDialog(this) == true)
            AddExcluded(dialog.FileName);
    }

    private void RemoveExcluded_Click(object sender, RoutedEventArgs e)
    {
        if (ExcludedList.SelectedItem is string selected)
            _excluded.Remove(selected);
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_saving) return;
        SettingsStatus.Text = string.Empty;

        if (!int.TryParse(UndoWindowBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int undoSeconds) ||
            undoSeconds < 5 || undoSeconds > 600)
        {
            SettingsStatus.Text = "زمان بازگشت باید عددی بین ۵ تا ۶۰۰ ثانیه باشد.";
            return;
        }

        var gestures = new[]
        {
            ("اصلاح هوشمند", SmartHotkeyBox.Gesture),
            ("تبدیل به فارسی", ForcePersianBox.Gesture),
            ("تبدیل به انگلیسی", ForceEnglishBox.Gesture),
            ("بازگشت", UndoHotkeyBox.Gesture)
        };
        if (gestures.Any(g => g.Item2.IsEmpty))
        {
            SettingsStatus.Text = "هر چهار میانبر باید تعیین شوند. برای پاک کردن یک کادر، دوباره روی آن کلیک کنید.";
            return;
        }

        if (gestures.Select(g => g.Item2).Distinct().Count() != gestures.Length)
        {
            SettingsStatus.Text = "میانبرها نباید با هم یکسان باشند.";
            return;
        }

        var candidate = _controller.Settings.Clone();
        candidate.Autostart = AutostartCheck.IsChecked == true;
        candidate.StartMinimized = StartMinimizedCheck.IsChecked == true;
        candidate.NotificationsEnabled = NotificationsCheck.IsChecked == true;
        candidate.SoundEnabled = SoundCheck.IsChecked == true;
        candidate.SwitchLayoutAfterFix = SwitchLayoutCheck.IsChecked == true;
        candidate.AutoUndoOnBackspace = AutoUndoCheck.IsChecked == true;
        candidate.RestoreClipboard = RestoreClipboardCheck.IsChecked == true;
        candidate.AllowClipboardSelectionFallback = ClipboardFallbackCheck.IsChecked == true;
        candidate.UndoWindowSeconds = undoSeconds;
        candidate.LastTextUnit = (LastUnitCombo.SelectedItem as UnitOption)?.Value ?? TextUnit.Word;
        candidate.SelectionReplacement = (ReplacementCombo.SelectedItem as ReplacementOption)?.Value ?? ReplacementMethod.TypeText;
        candidate.AutoFixMode = (AutoModeCombo.SelectedItem as AutoModeOption)?.Value ?? AutoFixMode.Off;
        candidate.AutoFixConfidence = ConfidenceSlider.Value / 100.0;
        candidate.Hotkeys.SmartFix = SmartHotkeyBox.Gesture.ToString();
        candidate.Hotkeys.ForcePersian = ForcePersianBox.Gesture.ToString();
        candidate.Hotkeys.ForceEnglish = ForceEnglishBox.Gesture.ToString();
        candidate.Hotkeys.Undo = UndoHotkeyBox.Gesture.ToString();
        candidate.ExcludedProcesses = _excluded.ToList();
        candidate.IgnoredWords = IgnoredWordsBox.Text
            .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (PersianLayoutCombo.SelectedItem is LayoutChoice persian)
            candidate.PersianLayoutId = persian.LayoutId;
        if (EnglishLayoutCombo.SelectedItem is LayoutChoice english)
            candidate.EnglishLayoutId = english.LayoutId;

        _saving = true;
        SaveButton.IsEnabled = false;
        try
        {
            var result = await _controller.ApplySettingsAsync(candidate);
            if (!result.Success)
            {
                SettingsStatus.Text = string.Join(Environment.NewLine, result.Errors);
                return;
            }

            if (result.Errors.Count > 0)
                ShowMessage(string.Join(Environment.NewLine, result.Errors), "ذخیره شد، با هشدار");

            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            _controller.Logger.Error("Saving settings from UI failed.", ex);
            SettingsStatus.Text = "ذخیره تنظیمات ناموفق بود. جزئیات در فایل گزارش ثبت شد.";
        }
        finally
        {
            _saving = false;
            SaveButton.IsEnabled = true;
        }
    }

    private void ResetHotkeys_Click(object sender, RoutedEventArgs e)
    {
        SmartHotkeyBox.Gesture = HotkeyGesture.Parse("Ctrl+Alt+Space");
        ForcePersianBox.Gesture = HotkeyGesture.Parse("Ctrl+Alt+F");
        ForceEnglishBox.Gesture = HotkeyGesture.Parse("Ctrl+Alt+E");
        UndoHotkeyBox.Gesture = HotkeyGesture.Parse("Ctrl+Alt+Z");
        UpdateHotkeyConflictText();
    }

    private void Diagnostics_Click(object sender, RoutedEventArgs e)
    {
        ShowMessage(_controller.BuildDiagnostics(), "گزارش وضعیت");
    }

    private void OpenLogs_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{_controller.Logger.LogDirectory}\"",
                UseShellExecute = true
            });
        }
        catch
        {
            SettingsStatus.Text = "باز کردن پوشه گزارش‌ها ناموفق بود.";
        }
    }

    private void ShowMessage(string text, string title)
    {
        MessageBox.Show(this, text, title, MessageBoxButton.OK, MessageBoxImage.Information,
            MessageBoxResult.OK, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private sealed record UnitOption(string Label, TextUnit Value)
    {
        public override string ToString() => Label;
    }

    private sealed record ReplacementOption(string Label, ReplacementMethod Value)
    {
        public override string ToString() => Label;
    }

    private sealed record AutoModeOption(string Label, AutoFixMode Value)
    {
        public override string ToString() => Label;
    }
}
