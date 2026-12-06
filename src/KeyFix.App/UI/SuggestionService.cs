using System.Windows;
using System.Windows.Threading;
using KeyFix.App.Services;
using KeyFix.Core.Detection;

namespace KeyFix.App.UI;

public sealed class SuggestionService : ISuggestionPresenter
{
    private readonly Dispatcher _dispatcher;
    private SuggestionWindow? _window;

    public SuggestionService()
    {
        _dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
    }

    public void Show(
        AutoFixSuggestion suggestion,
        long bufferRevision,
        Func<AutoFixSuggestion, long, Task> apply)
    {
        if (!_dispatcher.CheckAccess())
        {
            _dispatcher.BeginInvoke(() => Show(suggestion, bufferRevision, apply));
            return;
        }

        HideCore();
        var window = new SuggestionWindow(suggestion, bufferRevision, apply);
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_window, window)) _window = null;
        };
        _window = window;
        window.Show();
    }

    public void Hide()
    {
        if (_dispatcher.HasShutdownStarted) return;
        if (_dispatcher.CheckAccess()) HideCore();
        else _dispatcher.BeginInvoke(HideCore);
    }

    private void HideCore()
    {
        var window = _window;
        _window = null;
        if (window is null) return;
        try { window.Close(); }
        catch { /* ignored */ }
    }
}
