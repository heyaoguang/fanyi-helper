using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace FanyiHelper;

public partial class SettingsWindow : Window
{
    private readonly AppSettings _current;
    private readonly TranslationCache _cache;
    private bool _testing;

    /// <summary>保存设置时触发；App 负责写入配置并立即应用。</summary>
    public event Action<AppSettings>? SettingsSaved;
    public event Action? ResetBallPositionRequested;

    public SettingsWindow(AppSettings current, TranslationCache cache)
    {
        InitializeComponent();
        _current = current;
        _cache = cache;

        ApiKeyBox.Password = current.DeepSeekApiKey ?? "";
        CacheCheck.IsChecked = current.CacheEnabled;
        ShowBallCheck.IsChecked = current.ShowBall;
        AutoStartCheck.IsChecked = current.AutoStart;
        CacheStatus.Text = $"当前已缓存 {cache.Count} 条";
    }

    private void HeaderBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch { }
        }
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
    }

    private async void TestBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_testing) return;
        string apiKey = ApiKeyBox.Password.Trim();
        if (apiKey.Length == 0)
        {
            SetTestStatus("请先填写 API Key。", isError: true);
            return;
        }

        _testing = true;
        TestBtn.IsEnabled = false;
        TestBtn.Content = "测试中…";
        SetTestStatus("正在连接翻译服务…", isError: false);

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(25));
            string result = await TranslationService.TestAsync(apiKey, cts.Token);
            SetTestStatus($"连接成功：Hello world → {result}", isError: false);
        }
        catch (TranslationException ex)
        {
            SetTestStatus(ex.Message, isError: true);
        }
        catch (OperationCanceledException)
        {
            SetTestStatus("测试超时，请检查网络后重试。", isError: true);
        }
        catch (Exception ex)
        {
            Logger.Error("测试连接", ex);
            SetTestStatus("测试失败：" + ex.Message, isError: true);
        }
        finally
        {
            _testing = false;
            TestBtn.IsEnabled = true;
            TestBtn.Content = "测试连接";
        }
    }

    private void SetTestStatus(string message, bool isError)
    {
        TestStatus.Text = message;
        TestStatus.Foreground = new SolidColorBrush(isError
            ? Color.FromRgb(0xD9, 0x30, 0x25)
            : Color.FromRgb(0x22, 0xA5, 0x59));
    }

    private void ResetBallBtn_Click(object sender, RoutedEventArgs e)
    {
        ResetBallPositionRequested?.Invoke();
        SetMessage("已重置悬浮球位置。", isError: false);
    }

    private void ClearCacheBtn_Click(object sender, RoutedEventArgs e)
    {
        _cache.Clear();
        CacheStatus.Text = $"当前已缓存 {_cache.Count} 条";
        SetMessage("翻译缓存已清除。", isError: false);
    }

    private void SetMessage(string message, bool isError)
    {
        ErrorText.Text = message;
        ErrorText.Foreground = new SolidColorBrush(isError
            ? Color.FromRgb(0xD9, 0x30, 0x25)
            : Color.FromRgb(0x22, 0xA5, 0x59));
        ErrorText.Visibility = Visibility.Visible;
    }

    private void SaveBtn_Click(object sender, RoutedEventArgs e)
    {
        string apiKey = ApiKeyBox.Password.Trim();

        var updated = new AppSettings
        {
            DeepSeekApiKey = apiKey,
            TranslationEnabled = _current.TranslationEnabled,
            ShowBall = ShowBallCheck.IsChecked == true,
            BallLeft = _current.BallLeft,
            BallTop = _current.BallTop,
            CacheEnabled = CacheCheck.IsChecked == true,
            AutoStart = AutoStartCheck.IsChecked == true,
            FirstRunCompleted = true
        };

        SettingsSaved?.Invoke(updated);
        Close();
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}