using System.Windows;

namespace KeyFix.App.UI;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;

    public MainWindow(MainViewModel viewModel)
    {
        _viewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
    }

    public void ShowAndActivate()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        _viewModel.Refresh();
        Activate();
        Topmost = true;
        Topmost = false;
    }

    private void Window_Loaded(object sender, RoutedEventArgs e) => _viewModel.Refresh();

    private void ToggleSwitch_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.Controller.SetEnabled(!_viewModel.Controller.Enabled);
        _viewModel.Refresh();
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void CopyLastFix_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.Controller.LastFix is { } last)
            _viewModel.Controller.Clipboard.SetText(last.After);
    }
}
