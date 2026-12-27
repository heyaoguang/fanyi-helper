using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace FanyiHelper;

public partial class ScreenshotResultWindow : Window
{
    private readonly System.Drawing.Rectangle _anchorPx;
    private readonly DispatcherTimer _statusTimer;
    private string _translationText = "";
    private bool _isLoading;
    private bool _repositioning;

    /// <summary>用户点击“重新翻译”时触发，参数为当前文本框里的原文。</summary>
    public event Action<string>? TranslateRequested;

    public ScreenshotResultWindow(System.Drawing.Rectangle anchorPx)
    {
        InitializeComponent();
        _anchorPx = anchorPx;
        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.6) };
        _statusTimer.Tick += (_, _) =>
        {
            _statusTimer.Stop();
            StatusText.Text = "";
        };
        SizeChanged += (_, _) =>
        {
            if (IsVisible)
                Dispatcher.BeginInvoke(new Action(Reposition), DispatcherPriority.Background);
        };
    }

    public string CurrentText => OcrTextBox.Text.Trim();

    /// <summary>刚完成框选、尚未开始 OCR 时立即显示在选区正下方。</summary>
    public void ShowRecognizing()
    {
        _isLoading = true;
        _translationText = "";
        OcrTextBox.IsEnabled = false;
        OcrTextBox.Text = "";
        TranslationText.Text = "正在识别文字…";
        TranslationText.Foreground = Brushes.Gray;
        ErrorMessage.Visibility = Visibility.Collapsed;
        ErrorMessage.Text = "";
        StatusText.Text = "";
        CopyOcrBtn.IsEnabled = false;
        CopyTranslationBtn.IsEnabled = false;
        RetryBtn.IsEnabled = false;
        EnsureShown();
    }

    public void SetOcrText(string ocrText)
    {
        _isLoading = false;
        OcrTextBox.IsEnabled = true;
        OcrTextBox.Text = ocrText ?? "";
    }

    public void BeginLoading()
    {
        _isLoading = true;
        _translationText = "";
        OcrTextBox.IsEnabled = true;
        TranslationText.Text = "翻译中…";
        TranslationText.Foreground = Brushes.Gray;
        ErrorMessage.Visibility = Visibility.Collapsed;
        ErrorMessage.Text = "";
        CopyOcrBtn.IsEnabled = OcrTextBox.Text.Trim().Length > 0;
        CopyTranslationBtn.IsEnabled = false;
        RetryBtn.IsEnabled = false;
        StatusText.Text = "";
        Reposition();
    }

    public void ShowResult(string translation)
    {
        _isLoading = false;
        _translationText = translation ?? "";
        TranslationText.Text = _translationText;
        TranslationText.Foreground = new SolidColorBrush(Color.FromRgb(0x1B, 0x24, 0x30));
        ErrorMessage.Visibility = Visibility.Collapsed;
        CopyTranslationBtn.IsEnabled = _translationText.Length > 0;
        RetryBtn.IsEnabled = true;
        EnsureShown();
        Reposition();
    }

    public void ShowError(string message)
    {
        _isLoading = false;
        _translationText = "";
        OcrTextBox.IsEnabled = true;
        TranslationText.Text = "";
        ErrorMessage.Text = message;
        ErrorMessage.Visibility = Visibility.Visible;
        CopyTranslationBtn.IsEnabled = false;
        RetryBtn.IsEnabled = true;
        EnsureShown();
        Reposition();
    }

    public void ShowInfo(string message)
    {
        _isLoading = false;
        _translationText = "";
        OcrTextBox.IsEnabled = true;
        TranslationText.Text = "";
        ErrorMessage.Text = message;
        ErrorMessage.Visibility = Visibility.Visible;
        CopyOcrBtn.IsEnabled = OcrTextBox.Text.Trim().Length > 0;
        CopyTranslationBtn.IsEnabled = false;
        RetryBtn.IsEnabled = OcrTextBox.Text.Trim().Length > 0;
        EnsureShown();
        Reposition();
    }

    private void EnsureShown()
    {
        if (!IsVisible)
        {
            Opacity = 0;
            Show();
        }
    }

    private void Reposition()
    {
        if (!IsVisible || _repositioning) return;
        _repositioning = true;
        try
        {
            UpdateLayout();
            bool above = WindowPlacement.PositionBelowOrAbove(this, _anchorPx);

            TopPointerCanvas.Visibility = above ? Visibility.Collapsed : Visibility.Visible;
            BottomPointerCanvas.Visibility = above ? Visibility.Visible : Visibility.Collapsed;
            AlignPointer();
            Opacity = 1;
        }
        finally
        {
            _repositioning = false;
        }
    }

    private void AlignPointer()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        var rect = NativeMethods.GetWindowPixelRect(hwnd);
        if (rect.Width <= 0 || rect.Height <= 0) return;

        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        if (scale <= 0) scale = 1.0;

        double anchorCenterX = _anchorPx.Left + _anchorPx.Width / 2.0;
        double pointerLeft = (anchorCenterX - rect.Left) / scale - 9.0;
        double maxLeft = Math.Max(12.0, ActualWidth - 40.0);
        pointerLeft = Math.Min(Math.Max(pointerLeft, 12.0), maxLeft);

        Canvas.SetLeft(TopPointer, pointerLeft);
        Canvas.SetLeft(BottomPointer, pointerLeft);
    }

    private void HeaderBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch { }
        }
    }

    private void OcrTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        string t = OcrTextBox.Text.Trim();
        CopyOcrBtn.IsEnabled = t.Length > 0;
        RetryBtn.IsEnabled = !_isLoading && OcrTextBox.IsEnabled && t.Length > 0;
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