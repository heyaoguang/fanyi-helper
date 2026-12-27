using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace FanyiHelper;

public partial class ScreenshotResultWindow : Window
{
    private readonly DispatcherTimer _statusTimer;
    private string _translationText = "";
    private bool _isLoading;

    /// <summary>用户点击“重新翻译”时触发，参数为当前文本框里的原文。</summary>
    public event Action<string>? TranslateRequested;

    public ScreenshotResultWindow(string initialOcrText)
    {
        InitializeComponent();
        OcrTextBox.Text = initialOcrText ?? "";
        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.6) };
        _statusTimer.Tick += (_, _) =>
        {
            _statusTimer.Stop();
            StatusText.Text = "";
        };
        Loaded += (_, _) => CenterOnScreen();
    }

    private void CenterOnScreen()
    {
        var wa = SystemParameters.WorkArea;
        UpdateLayout();
        Left = wa.Left + Math.Max(0, (wa.Width - ActualWidth) / 2);
        Top = wa.Top + Math.Max(0, (wa.Height - ActualHeight) / 2);
    }

    public string CurrentText => OcrTextBox.Text.Trim();

    public void BeginLoading()
    {
        _isLoading = true;
        _translationText = "";
        TranslationText.Text = "翻译中…";
        TranslationText.Foreground = System.Windows.Media.Brushes.Gray;
        ErrorMessage.Visibility = Visibility.Collapsed;
        ErrorMessage.Text = "";
        CopyTranslationBtn.IsEnabled = false;
        RetryBtn.IsEnabled = false;
        StatusText.Text = "";
    }

    public void ShowResult(string translation)
    {
        _isLoading = false;
        _translationText = translation ?? "";
        TranslationText.Text = _translationText;
        TranslationText.Foreground = new System.Windows.Media.SolidColorBrush(
            System.Windows.Media.Color.FromRgb(0x1B, 0x24, 0x30));
        ErrorMessage.Visibility = Visibility.Collapsed;
        CopyTranslationBtn.IsEnabled = _translationText.Length > 0;
        RetryBtn.IsEnabled = true;
    }

    public void ShowError(string message)
    {
        _isLoading = false;
        _translationText = "";
        TranslationText.Text = "";
        ErrorMessage.Text = message;
        ErrorMessage.Visibility = Visibility.Visible;
        CopyTranslationBtn.IsEnabled = false;
        RetryBtn.IsEnabled = true;
    }

    public void ShowInfo(string message)
    {
        _isLoading = false;
        _translationText = "";
        TranslationText.Text = "";
        ErrorMessage.Text = message;
        ErrorMessage.Visibility = Visibility.Visible;
        CopyTranslationBtn.IsEnabled = false;
        RetryBtn.IsEnabled = OcrTextBox.Text.Trim().Length > 0;
    }

    private void HeaderBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch { }
        }
    }

    private void OcrTextBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        string t = OcrTextBox.Text.Trim();
        CopyOcrBtn.IsEnabled = t.Length > 0;
        RetryBtn.IsEnabled = !_isLoading && t.Length > 0;
    }

    private void CopyOcrBtn_Click(object sender, RoutedEventArgs e)
    {
        if (TryCopy(OcrTextBox.Text.Trim())) ShowStatus("已复制原文");
    }

    private void CopyTranslationBtn_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_translationText)) return;
        if (TryCopy(_translationText)) ShowStatus("已复制译文");
    }

    private bool TryCopy(string text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        for (int i = 0; i < 3; i++)
        {
            try
            {
                System.Windows.Clipboard.SetText(text);
                return true;
            }
            catch
            {
                System.Threading.Thread.Sleep(20);
            }
        }
        return false;
    }

    private void ShowStatus(string text)
    {
        StatusText.Text = text;
        _statusTimer.Stop();
        _statusTimer.Start();
    }

    private void RetryBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_isLoading) return;
        string t = OcrTextBox.Text.Trim();
        if (t.Length == 0) return;
        TranslateRequested?.Invoke(t);
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}