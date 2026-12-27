using System.Windows;
using System.Windows.Threading;

namespace FanyiHelper;

public partial class TranslationPopupWindow : Window
{
    private readonly App _app;
    private readonly DispatcherTimer _statusTimer;
    private System.Drawing.Rectangle? _anchorBoundsPx;
    private System.Drawing.Point? _anchorCursorPx;
    private string _sourceText = "";
    private string _translationText = "";
    private bool _isLoading;

    public event Action? RetryRequested;
    public event Action? DismissRequested;

    public string SourceText => _sourceText;
    public System.Drawing.Rectangle? AnchorBoundsPx => _anchorBoundsPx;
    public System.Drawing.Point? AnchorCursorPx => _anchorCursorPx;

    public TranslationPopupWindow(App app)
    {
        InitializeComponent();
        _app = app;
        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.6) };
        _statusTimer.Tick += (_, _) =>
        {
            _statusTimer.Stop();
            StatusText.Text = "";
        };
    }

    public void BeginLoading(string sourceText, System.Drawing.Rectangle? boundsPx, System.Drawing.Point? cursorPx)
    {
        _sourceText = sourceText;
        _translationText = "";
        _anchorBoundsPx = boundsPx;
        _anchorCursorPx = cursorPx;
        _isLoading = true;

        OriginalText.Text = sourceText;
        TranslationText.Text = "翻译中…";
        TranslationText.Foreground = System.Windows.Media.Brushes.Gray;
        ErrorMessage.Visibility = Visibility.Collapsed;
        ErrorMessage.Text = "";
        StatusText.Text = "";
        CopyOriginalBtn.IsEnabled = true;
        CopyTranslationBtn.IsEnabled = false;
        RetryBtn.IsEnabled = false;

        ShowAndPosition();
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
        Reposition();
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
        Reposition();
    }

    private void ShowAndPosition()
    {
        if (!IsVisible)
        {
            Opacity = 0;
            Show();
        }
        UpdateLayout();
        Reposition();
        Opacity = 1;
    }

    public void Reposition()
    {
        if (!IsVisible) return;
        UpdateLayout();
        bool above = false;
        if (_anchorBoundsPx.HasValue)
        {
            above = WindowPlacement.PositionBelowOrAbove(this, _anchorBoundsPx.Value);
        }
        else if (_anchorCursorPx.HasValue)
        {
            above = WindowPlacement.PositionNearPoint(this, _anchorCursorPx.Value);
        }

        TopPointerCanvas.Visibility = above ? Visibility.Collapsed : Visibility.Visible;
        BottomPointerCanvas.Visibility = above ? Visibility.Visible : Visibility.Collapsed;
    }

    private void CopyOriginalBtn_Click(object sender, RoutedEventArgs e)
    {
        if (TryCopy(_sourceText)) ShowStatus("已复制原文");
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
        RetryRequested?.Invoke();
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e)
    {
        DismissRequested?.Invoke();
    }
}