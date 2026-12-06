using System.Windows;
using System.Windows.Controls;
using KeyFix.Core.Models;

namespace KeyFix.App.UI;

public partial class TestWindow : Window
{
    private readonly KeyFixController _controller;
    private bool _updating;

    public TestWindow(KeyFixController controller)
    {
        _controller = controller;
        InitializeComponent();
        DirectionCombo.ItemsSource = new[]
        {
            new DirectionOption("تشخیص خودکار", LayoutDirection.Auto),
            new DirectionOption("فارسی به انگلیسی", LayoutDirection.PersianToEnglish),
            new DirectionOption("انگلیسی به فارسی", LayoutDirection.EnglishToPersian)
        };
        DirectionCombo.DisplayMemberPath = nameof(DirectionOption.Label);
        DirectionCombo.SelectedIndex = 0;
        InputText.Text = "sghl";
        UpdateOutput();
    }

    private LayoutDirection SelectedDirection =>
        (DirectionCombo.SelectedItem as DirectionOption)?.Direction ?? LayoutDirection.Auto;

    private void InputText_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_updating) return;
        UpdateOutput();
    }

    private void DirectionCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updating) return;
        UpdateOutput();
    }

    private void UpdateOutput()
    {
        if (OutputText is null || DetectedText is null || DetectionDetail is null) return;

        string input = InputText.Text;
        if (string.IsNullOrEmpty(input))
        {
            OutputText.Text = string.Empty;
            DetectedText.Text = "در انتظار ورودی";
            DetectionDetail.Text = "متن را وارد کنید تا جهت تبدیل و پیام موتور نمایش داده شود.";
            return;
        }

        var outcome = _controller.Conversion.Convert(input, SelectedDirection);
        OutputText.Text = outcome.Changed ? outcome.Converted : input;
        DetectedText.Text = outcome.Changed
            ? outcome.Direction == LayoutDirection.EnglishToPersian ? "انگلیسی به فارسی" : "فارسی به انگلیسی"
            : "تبدیلی انجام نشد";
        DetectionDetail.Text = outcome.Message +
            (outcome.Confidence > 0 ? $" (اطمینان: {outcome.Confidence:P0})" : string.Empty);
    }

    private void Example_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { CommandParameter: string example })
        {
            _updating = true;
            InputText.Text = example;
            DirectionCombo.SelectedIndex = 0;
            _updating = false;
            UpdateOutput();
        }
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        _updating = true;
        InputText.Text = string.Empty;
        _updating = false;
        UpdateOutput();
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(OutputText.Text))
            _controller.Clipboard.SetText(OutputText.Text);
    }

    private void Swap_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(OutputText.Text)) return;
        _updating = true;
        var oldOutput = OutputText.Text;
        InputText.Text = oldOutput;
        DirectionCombo.SelectedIndex = SelectedDirection switch
        {
            LayoutDirection.PersianToEnglish => 2,
            LayoutDirection.EnglishToPersian => 1,
            _ => 0
        };
        _updating = false;
        UpdateOutput();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private sealed record DirectionOption(string Label, LayoutDirection Direction)
    {
        public override string ToString() => Label;
    }
}
