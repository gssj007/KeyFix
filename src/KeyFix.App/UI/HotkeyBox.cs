using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KeyFix.Core.Settings;

namespace KeyFix.App.UI;

/// <summary>Captures a global hotkey chord with WPF key events and validates it immediately.</summary>
public sealed class HotkeyBox : TextBox
{
    private HotkeyGesture _gesture;
    private bool _capturing;

    public HotkeyBox()
    {
        IsReadOnly = true;
        IsReadOnlyCaretVisible = false;
        Cursor = Cursors.Hand;
        FlowDirection = FlowDirection.LeftToRight;
        TextAlignment = TextAlignment.Left;
        FontFamily = new System.Windows.Media.FontFamily("Cascadia Mono, Consolas, Segoe UI");
        FontSize = 12.5;
        GotKeyboardFocus += (_, _) => BeginCapture();
        LostKeyboardFocus += (_, _) => EndCapture();
        PreviewKeyDown += OnPreviewKeyDown;
        PreviewMouseLeftButtonDown += (_, _) => Focus();
        UpdateDisplay();
    }

    public event EventHandler? GestureChanged;

    public HotkeyGesture Gesture
    {
        get => _gesture;
        set
        {
            _gesture = value;
            if (!_capturing) UpdateDisplay();
            GestureChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public string ErrorText { get; private set; } = string.Empty;

    private void BeginCapture()
    {
        _capturing = true;
        ErrorText = string.Empty;
        FlowDirection = FlowDirection.RightToLeft;
        TextAlignment = TextAlignment.Right;
        Text = "کلیدها را فشار دهید…";
        SelectAll();
    }

    private void EndCapture()
    {
        _capturing = false;
        UpdateDisplay();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!_capturing) return;

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (IsModifierKey(key)) return;

        if (key == Key.Escape)
        {
            e.Handled = true;
            EndCapture();
            Keyboard.ClearFocus();
            return;
        }

        if (key is Key.Back or Key.Delete && Keyboard.Modifiers == ModifierKeys.None)
        {
            e.Handled = true;
            _gesture = HotkeyGesture.Empty;
            ErrorText = string.Empty;
            UpdateDisplay();
            GestureChanged?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (key == Key.Tab && Keyboard.Modifiers == ModifierKeys.None)
        {
            EndCapture();
            return;
        }

        e.Handled = true;
        var modifiers = ToHotkeyModifiers(Keyboard.Modifiers);
        uint virtualKey = (uint)KeyInterop.VirtualKeyFromKey(key);
        if (virtualKey == 0) return;

        if (modifiers == HotkeyModifiers.None)
        {
            ErrorText = "حداقل یکی از کلیدهای Ctrl، Alt، Shift یا Win لازم است.";
            ShowError();
            return;
        }

        var candidate = new HotkeyGesture(modifiers, virtualKey);
        if (!HotkeyGesture.TryParse(candidate.ToString(), out var parsed, out var error))
        {
            ErrorText = error;
            ShowError();
            return;
        }

        _gesture = parsed;
        ErrorText = string.Empty;
        UpdateDisplay();
        GestureChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ShowError()
    {
        FlowDirection = FlowDirection.RightToLeft;
        TextAlignment = TextAlignment.Right;
        Text = ErrorText;
    }

    private void UpdateDisplay()
    {
        FlowDirection = FlowDirection.LeftToRight;
        TextAlignment = TextAlignment.Left;
        Text = _gesture.IsEmpty ? "تعیین نشده" : _gesture.ToString();
    }

    private static bool IsModifierKey(Key key) => key is
        Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or
        Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.System;

    private static HotkeyModifiers ToHotkeyModifiers(ModifierKeys modifiers)
    {
        var result = HotkeyModifiers.None;
        if (modifiers.HasFlag(ModifierKeys.Control)) result |= HotkeyModifiers.Control;
        if (modifiers.HasFlag(ModifierKeys.Alt)) result |= HotkeyModifiers.Alt;
        if (modifiers.HasFlag(ModifierKeys.Shift)) result |= HotkeyModifiers.Shift;
        if (modifiers.HasFlag(ModifierKeys.Windows)) result |= HotkeyModifiers.Win;
        return result;
    }
}
