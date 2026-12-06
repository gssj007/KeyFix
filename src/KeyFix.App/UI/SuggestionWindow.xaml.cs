using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using KeyFix.App.Native;
using KeyFix.Core.Detection;

namespace KeyFix.App.UI;

public partial class SuggestionWindow : Window
{
    private readonly AutoFixSuggestion _suggestion;
    private readonly long _revision;
    private readonly Func<AutoFixSuggestion, long, Task> _apply;
    private readonly DispatcherTimer _dismissTimer;
    private bool _closed;

    public SuggestionWindow(AutoFixSuggestion suggestion, long revision, Func<AutoFixSuggestion, long, Task> apply)
    {
        _suggestion = suggestion;
        _revision = revision;
        _apply = apply;
        InitializeComponent();

        OriginalText.Text = suggestion.OriginalToken;
        CorrectedText.Text = suggestion.CorrectedToken;
        ConfidenceText.Text = $"اطمینان {suggestion.Confidence:P0}";

        _dismissTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(12) };
        _dismissTimer.Tick += (_, _) => HideAnimated();
        _dismissTimer.Start();

        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        // Never steal keyboard focus from the application the user is typing in.
        var handle = new WindowInteropHelper(this).Handle;
        long exStyle = NativeMethods.GetWindowLongPtr(handle, -20).ToInt64();
        exStyle |= 0x08000000; // WS_EX_NOACTIVATE
        exStyle |= 0x00000080; // WS_EX_TOOLWINDOW
        NativeMethods.SetWindowLongPtr(handle, -20, new IntPtr(exStyle));
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Reposition();
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(Reposition));
        Opacity = 0;
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
    }

    private void Reposition()
    {
        if (!IsVisible || ActualHeight <= 0 || ActualWidth <= 0) return;
        var area = SystemParameters.WorkArea;
        Left = Math.Max(area.Left + 16, area.Right - ActualWidth - 16);
        Top = Math.Max(area.Top + 16, area.Bottom - ActualHeight - 18);
    }

    private async void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (_closed) return;
        _closed = true;
        _dismissTimer.Stop();
        Hide();
        try { await _apply(_suggestion, _revision); }
        catch { /* controller handles and logs */ }
        Close();
    }

    private void Dismiss_Click(object sender, RoutedEventArgs e) => HideAnimated();

    private void HideAnimated()
    {
        if (_closed) return;
        _closed = true;
        _dismissTimer.Stop();
        var animation = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(120));
        animation.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, animation);
    }
}
