using System.Windows;
using System.Windows.Threading;

namespace FanyiHelper;

public partial class App : Application
{
    private Mutex? _singleInstanceMutex;
    private EventWaitHandle? _showSettingsEvent;
    private SettingsStore _store = null!;
    private TranslationCache _cache = null!;
    private TranslationService _service = null!;
    private TrayIconManager? _tray;
    private FloatingBallWindow? _ball;
    private TranslationPopupWindow? _popup;
    private GlobalMouseHook? _mouseHook;
    private GlobalKeyboardHook? _keyboardHook;
    private GlobalHotkey? _screenshotHotkey;
    private bool _hotkeyConflictNotified;
    private SettingsWindow? _settingsWindow;
    private ToastWindow? _toast;
    private ScreenshotOverlayWindow? _overlay;
    private ScreenshotResultWindow? _screenshotResult;
    private OcrService? _ocr;
    private string? _ocrInitError;
    private CancellationTokenSource? _popupCts;
    private CancellationTokenSource? _screenshotCts;
    private System.Drawing.Bitmap? _screenshotBackdrop;
    private System.Drawing.Rectangle _screenshotVirtualPx;
    private int _popupRequestId;
    private bool _exiting;
    private bool _screenshotMode;
    private DateTime _lastHandledSelectionUtc = DateTime.MinValue;
    private readonly uint _ownPid = (uint)Environment.ProcessId;

    public AppSettings Settings { get; private set; } = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, @"Local\FanyiHelper.SingleInstance", out bool createdNew);
        if (!createdNew)
        {
            // 已有实例在运行：通知它打开设置窗口，然后退出本次启动。
            try
            {
                using var showEvent = EventWaitHandle.OpenExisting(@"Local\FanyiHelper.ShowSettings");
                showEvent.Set();
            }
            catch { }
            Shutdown();
            return;
        }

        try
        {
            _showSettingsEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\FanyiHelper.ShowSettings");
            var listener = new Thread(() =>
            {
                try
                {
                    while (_showSettingsEvent.WaitOne())
                    {
                        Dispatcher.BeginInvoke(new Action(ShowSettings));
                    }
                }
                catch { }
            })
            {
                IsBackground = true,
                Name = "FanyiHelper.ShowSettingsListener"
            };
            listener.Start();
        }
        catch { }

        DispatcherUnhandledException += (_, args) =>
        {
            Logger.Error("未处理的界面异常", args.Exception);
            ShowToast("出现了一个错误，已记录到日志。", 3.0);
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex) Logger.Error("未处理的后台异常", ex);
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Logger.Error("未观察的任务异常", args.Exception);
            args.SetObserved();
        };

        _store = new SettingsStore();
        Settings = _store.Load();
        Settings.AutoStart = AutostartManager.IsEnabled();
        _cache = new TranslationCache(_store.CachePath);
        _service = new TranslationService(Settings, _cache);

        try
        {
            _ocr = new OcrService();
        }
        catch (Exception ex)
        {
            _ocrInitError = ex.Message;
            Logger.Error("初始化 Windows OCR", ex);
        }

        CreateTray();
        InstallHooks();
        SetupScreenshotHotkey();

        if (Settings.ShowBall) ShowBall();
        UpdateTrayState();
        UpdateScreenshotHotkey();

        SessionEnding += (_, _) => ExitApp();

        if (string.IsNullOrWhiteSpace(Settings.DeepSeekApiKey) ||
            !Settings.FirstRunCompleted)
        {
            Dispatcher.BeginInvoke(new Action(ShowSettings), DispatcherPriority.ApplicationIdle);
        }
    }

    private void CreateTray()
    {
        _tray = new TrayIconManager();
        _tray.ToggleTranslationRequested += ToggleTranslation;
        _tray.ScreenshotRequested += StartScreenshotMode;
        _tray.SettingsRequested += ShowSettings;
        _tray.AutoStartToggleRequested += ToggleAutoStart;
        _tray.ShowBallToggleRequested += ToggleShowBall;
        _tray.ClearCacheRequested += ClearCacheFromTray;
        _tray.AboutRequested += ShowAbout;
        _tray.ExitRequested += ExitApp;
    }

    private void InstallHooks()
    {
        _mouseHook = new GlobalMouseHook();
        _mouseHook.LeftButtonDown += pt =>
            Dispatcher.BeginInvoke(new Action(() => HandleGlobalLeftDown(pt)));
        _mouseHook.LeftButtonUp += (pt, drag) =>
            Dispatcher.BeginInvoke(new Action(() => HandleGlobalLeftUp(pt, drag)));
        if (!_mouseHook.Install())
        {
            ShowToast("鼠标钩子安装失败，划词翻译可能不可用。", 3.0);
        }

        _keyboardHook = new GlobalKeyboardHook();
        _keyboardHook.EscapePressed += () =>
            Dispatcher.BeginInvoke(new Action(HandleGlobalEscape));
        _keyboardHook.Install();
    }

    private void SetupScreenshotHotkey()
    {
        _screenshotHotkey = new GlobalHotkey();
        _screenshotHotkey.Pressed += () =>
            Dispatcher.BeginInvoke(new Action(HandleScreenshotHotkey));
    }

    /// <summary>F9 仅在划词翻译开启时注册/生效，关闭时立刻注销，不占用系统里的 F9。</summary>
    private void UpdateScreenshotHotkey()
    {
        if (_screenshotHotkey == null || _exiting) return;

        bool shouldRegister = Settings.TranslationEnabled;
        if (shouldRegister)
        {
            if (!_screenshotHotkey.IsRegistered)
            {
                bool ok = _screenshotHotkey.Register();
                if (ok)
                {
                    _hotkeyConflictNotified = false;
                }
                else if (!_hotkeyConflictNotified)
                {
                    _hotkeyConflictNotified = true;
                    ShowToast("F9 已被其他程序占用，右键悬浮球仍可截图。", 3.0);
                }
            }
        }
        else
        {
            _screenshotHotkey.Unregister();
            _hotkeyConflictNotified = false;
        }
    }

    private void HandleScreenshotHotkey()
    {
        if (_exiting || _screenshotMode || _overlay != null) return;
        if (!Settings.TranslationEnabled) return;
        StartScreenshotMode();
    }

    // ---------------- 悬浮球与状态 ----------------

    private void ShowBall()
    {
        if (_ball == null)
        {
            var ball = new FloatingBallWindow(this);
            _ball = ball;
            ball.InitializePosition();
            ball.UpdateState(Settings.TranslationEnabled);
            ball.Closing += (_, args) =>
            {
                if (_exiting) return;
                args.Cancel = true;
                Settings.ShowBall = false;
                SaveSettings();
                if (ball.IsVisible) ball.Hide();
                UpdateTrayState();
            };
            ball.Show();
        }
        else
        {
            _ball.UpdateState(Settings.TranslationEnabled);
            if (!_ball.IsVisible) _ball.Show();
        }
    }

    private void HideBall()
    {
        if (_ball != null && _ball.IsVisible) _ball.Hide();
    }

    private void RestoreBallIfNeeded()
    {
        if (Settings.ShowBall) ShowBall();
        else HideBall();
    }

    public void ToggleTranslation()
    {
        Settings.TranslationEnabled = !Settings.TranslationEnabled;
        SaveSettings();
        _ball?.UpdateState(Settings.TranslationEnabled);
        UpdateTrayState();
        UpdateScreenshotHotkey();

        if (!Settings.TranslationEnabled)
        {
            HidePopup();
            ShowToast("划词翻译已关闭");
        }
        else
        {
            ShowToast("划词翻译已开启：左键拖选英文，松开即显示译文");
        }
    }

    private void ToggleShowBall()
    {
        if (Settings.ShowBall)
        {
            Settings.ShowBall = false;
            HideBall();
            SaveSettings();
            UpdateTrayState();
            ShowToast("悬浮球已隐藏，可在托盘菜单重新显示");
        }
        else
        {
            Settings.ShowBall = true;
            ShowBall();
            SaveSettings();
            UpdateTrayState();
            ShowToast("悬浮球已显示");
        }
    }

    private void ToggleAutoStart()
    {
        bool want = !Settings.AutoStart;
        AutostartManager.Apply(want);
        bool actual = AutostartManager.IsEnabled();
        Settings.AutoStart = actual;
        SaveSettings();
        UpdateTrayState();

        if (actual == want) ShowToast(want ? "已开启开机自启" : "已关闭开机自启");
        else ShowToast("修改开机自启失败，请检查系统权限");
    }

    private void ClearCacheFromTray()
    {
        _cache.Clear();
        ShowToast("翻译缓存已清除");
    }

    private void ShowAbout()
    {
        ShowToast("翻译助手 v1.0\n英文 → 简体中文 · 划词翻译与截图翻译\n翻译：在线 API · 识别：Windows 本地 OCR", 4.0);
    }

    private void UpdateTrayState()
    {
        _tray?.UpdateState(Settings.TranslationEnabled, Settings.ShowBall, Settings.AutoStart);
    }

    public void SaveSettings()
    {
        _store.Save(Settings);
    }

    // ---------------- 设置窗口 ----------------

    private void ShowSettings()
    {
        if (_settingsWindow != null)
        {
            if (_settingsWindow.WindowState == WindowState.Minimized) _settingsWindow.WindowState = WindowState.Normal;
            _settingsWindow.Activate();
            return;
        }

        var win = new SettingsWindow(Settings, _cache);
        win.SettingsSaved += ApplySettingsFromDialog;
        win.ResetBallPositionRequested += () => _ball?.ResetPosition();
        win.Closed += (_, _) =>
        {
            if (ReferenceEquals(_settingsWindow, win)) _settingsWindow = null;
        };
        _settingsWindow = win;
        win.Show();
        win.Activate();
    }

    private void ApplySettingsFromDialog(AppSettings updated)
    {
        bool missingKey = string.IsNullOrWhiteSpace(updated.DeepSeekApiKey);

        // TranslationService 持有 Settings 引用，这里原地更新，不替换对象
        Settings.DeepSeekApiKey = updated.DeepSeekApiKey;
        Settings.ShowBall = updated.ShowBall;
        Settings.CacheEnabled = updated.CacheEnabled;
        Settings.AutoStart = updated.AutoStart;
        Settings.FirstRunCompleted = true;

        AutostartManager.Apply(Settings.AutoStart);
        Settings.AutoStart = AutostartManager.IsEnabled();
        SaveSettings();

        if (Settings.ShowBall) ShowBall();
        else HideBall();
        _ball?.UpdateState(Settings.TranslationEnabled);
        UpdateTrayState();
        UpdateScreenshotHotkey();

        if (missingKey) ShowToast("设置已保存。尚未填写翻译 API Key，在线翻译暂不可用。", 3.2);
        else ShowToast("设置已保存");
    }

    // ---------------- 全局鼠标 / 键盘事件 ----------------

    private void HandleGlobalLeftDown(System.Drawing.Point pt)
    {
        if (_popup != null && _popup.IsVisible && !WindowPlacement.IsPointInsideWindow(_popup, pt))
        {
            HidePopup();
        }
    }

    private void HandleGlobalLeftUp(System.Drawing.Point pt, bool drag)
    {
        if (_exiting || _screenshotMode || _overlay != null) return;
        if (!drag || !Settings.TranslationEnabled) return;
        if (NativeMethods.GetForegroundProcessId() == _ownPid) return;

        var now = DateTime.UtcNow;
        if ((now - _lastHandledSelectionUtc).TotalMilliseconds < 120) return;
        _lastHandledSelectionUtc = now;

        _ = HandleSelectionAsync(pt);
    }

    private void HandleGlobalEscape()
    {
        if (_screenshotMode || _overlay != null) return; // 遮罩窗口自己处理 Esc
        if (_popup != null && _popup.IsVisible) HidePopup();
    }

    private async Task HandleSelectionAsync(System.Drawing.Point cursorPt)
    {
        try
        {
            HidePopup();
            await Task.Delay(90);
            var sel = await SelectionReader.TryReadAsync();
            if (sel == null) return;

            string text = TextTools.NormalizeInput(sel.Text);
            if (text.Length == 0 || !TextTools.ContainsEnglishLetters(text)) return;

            System.Drawing.Rectangle? bounds = null;
            if (sel.BoundsPx.HasValue)
            {
                var b = sel.BoundsPx.Value;
                if (b.Width > 1 && b.Height > 1)
                {
                    bounds = new System.Drawing.Rectangle(
                        (int)Math.Round(b.X),
                        (int)Math.Round(b.Y),
                        Math.Max(1, (int)Math.Round(b.Width)),
                        Math.Max(1, (int)Math.Round(b.Height)));
                }
            }

            await TranslateForPopupAsync(text, bounds, bounds.HasValue ? null : cursorPt);
        }
        catch (Exception ex)
        {
            Logger.Error("划词取词", ex);
        }
    }

    // ---------------- 划词翻译下拉框 ----------------

    private TranslationPopupWindow EnsurePopup()
    {
        if (_popup == null)
        {
            _popup = new TranslationPopupWindow(this);
            _popup.RetryRequested += () => { _ = RetryPopupAsync(); };
            _popup.DismissRequested += HidePopup;
            _popup.Closing += (_, args) =>
            {
                if (_exiting) return;
                args.Cancel = true;
                HidePopup();
            };
        }
        return _popup;
    }

    private void HidePopup()
    {
        _popupRequestId++;
        _popupCts?.Cancel();
        _popupCts = null;
        if (_popup != null && _popup.IsVisible) _popup.Hide();
    }

    private Task RetryPopupAsync()
    {
        if (_popup == null || !_popup.IsVisible) return Task.CompletedTask;
        string text = _popup.SourceText;
        if (string.IsNullOrWhiteSpace(text)) return Task.CompletedTask;
        return TranslateForPopupAsync(text, _popup.AnchorBoundsPx, _popup.AnchorCursorPx);
    }

    private async Task TranslateForPopupAsync(string text, System.Drawing.Rectangle? bounds, System.Drawing.Point? cursor)
    {
        var popup = EnsurePopup();
        _popupCts?.Cancel();
        var cts = new CancellationTokenSource();
        _popupCts = cts;
        int requestId = ++_popupRequestId;

        popup.BeginLoading(text, bounds, cursor);
        try
        {
            string result = await _service.TranslateAsync(text, cts.Token);
            if (requestId != _popupRequestId || cts != _popupCts || !popup.IsVisible) return;
            popup.ShowResult(result);
        }
        catch (OperationCanceledException)
        {
        }
        catch (TranslationException ex)
        {
            if (requestId == _popupRequestId && cts == _popupCts && popup.IsVisible) popup.ShowError(ex.Message);
        }
        catch (Exception ex)
        {
            Logger.Error("在线翻译", ex);
            if (requestId == _popupRequestId && cts == _popupCts && popup.IsVisible)
                popup.ShowError("翻译失败：" + ex.Message);
        }
    }

    // ---------------- 截图翻译 ----------------

    public void StartScreenshotMode()
    {
        if (_screenshotMode || _exiting) return;
        _screenshotMode = true;
        HidePopup();

        try
        {
            _screenshotResult?.Close();
            _screenshotResult = null;
        }
        catch { }

        if (_ball != null && _ball.IsVisible) _ball.Hide();

        // 先冻结当前屏幕，再显示不透明的遮罩窗口：既避免遮罩被截进结果，
        // 也避免透明分层窗口在高 DPI/顶层窗口下出现鼠标点击穿透的问题。
        System.Drawing.Bitmap backdrop;
        System.Drawing.Rectangle vsPx;
        try
        {
            backdrop = ScreenCaptureHelper.CaptureVirtualScreen(out vsPx);
        }
        catch (Exception ex)
        {
            Logger.Error("整屏截图", ex);
            _screenshotMode = false;
            RestoreBallIfNeeded();
            ShowToast("截图失败：" + ex.Message, 3.0);
            return;
        }

        System.Windows.Media.Imaging.BitmapSource source;
        try
        {
            source = ScreenCaptureHelper.ToBitmapSource(backdrop);
        }
        catch (Exception ex)
        {
            Logger.Error("生成截图背景", ex);
            backdrop.Dispose();
            _screenshotMode = false;
            RestoreBallIfNeeded();
            ShowToast("截图失败：" + ex.Message, 3.0);
            return;
        }

        _screenshotBackdrop = backdrop;
        _screenshotVirtualPx = vsPx;

        var overlay = new ScreenshotOverlayWindow(source);
        _overlay = overlay;
        overlay.SelectionCompleted += rect => OnScreenshotCompleted(overlay, rect);
        overlay.Cancelled += () => OnScreenshotCancelled(overlay);
        overlay.Closed += (_, _) =>
        {
            if (ReferenceEquals(_overlay, overlay)) _overlay = null;
        };
        overlay.Show();
        overlay.Activate();
        overlay.Focus();
    }

    private void OnScreenshotCompleted(ScreenshotOverlayWindow overlay, System.Drawing.Rectangle rectPx)
    {
        if (!ReferenceEquals(_overlay, overlay)) return;
        _overlay = null;

        var full = _screenshotBackdrop;
        var vs = _screenshotVirtualPx;
        _screenshotBackdrop = null;

        // 等遮罩窗口的事件处理先返回，再关闭窗口、裁剪
        Dispatcher.BeginInvoke(new Action(() =>
        {
            try { overlay.Close(); } catch { }

            System.Drawing.Bitmap? cropped = null;
            try
            {
                if (full != null)
                {
                    int x = Math.Max(0, rectPx.Left - vs.Left);
                    int y = Math.Max(0, rectPx.Top - vs.Top);
                    int w = Math.Min(rectPx.Width, full.Width - x);
                    int h = Math.Min(rectPx.Height, full.Height - y);
                    if (w > 0 && h > 0)
                    {
                        cropped = full.Clone(new System.Drawing.Rectangle(x, y, w, h),
                            System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error("裁剪截图", ex);
            }
            finally
            {
                full?.Dispose();
            }

            _screenshotMode = false;
            RestoreBallIfNeeded();

            if (cropped == null)
            {
                ShowToast("截图失败：选区超出屏幕范围。", 3.0);
                return;
            }

            _ = ProcessScreenshotBitmapAsync(cropped, rectPx);
        }), DispatcherPriority.Send);
    }

    private void OnScreenshotCancelled(ScreenshotOverlayWindow overlay)
    {
        if (!ReferenceEquals(_overlay, overlay)) return;
        _overlay = null;
        var full = _screenshotBackdrop;
        _screenshotBackdrop = null;

        Dispatcher.BeginInvoke(new Action(() =>
        {
            try { overlay.Close(); } catch { }
            try { full?.Dispose(); } catch { }
            _screenshotMode = false;
            RestoreBallIfNeeded();
        }), DispatcherPriority.Send);
    }

    private async Task ProcessScreenshotBitmapAsync(System.Drawing.Bitmap? bmp, System.Drawing.Rectangle anchorPx)
    {
        if (bmp == null) return;
        ScreenshotResultWindow? win = null;
        try
        {
            // 框选完成后立刻在选区正下方显示卡片，再开始 OCR，避免用户等待时没有反馈。
            win = OpenScreenshotResultWindow(anchorPx);
            win.ShowRecognizing();

            if (_ocr == null)
            {
                win.ShowInfo("本地 OCR 不可用：" + (_ocrInitError ?? "未安装英文 OCR 语言包。"));
                return;
            }

            string ocrText = "";
            try
            {
                ocrText = (await _ocr.RecognizeAsync(bmp) ?? "").Trim();
            }
            catch (Exception ex)
            {
                Logger.Error("OCR 识别", ex);
                if (win.IsVisible) win.ShowInfo("OCR 识别失败：" + ex.Message);
                return;
            }
            finally
            {
                bmp.Dispose();
                bmp = null;
            }

            if (!win.IsVisible) return;
            win.SetOcrText(ocrText);
            if (ocrText.Length == 0)
            {
                win.ShowInfo("未识别到文字。可以重新框选，或在上方文本框手动输入英文后点击“重新翻译”。");
            }
            else if (!TextTools.ContainsEnglishLetters(ocrText))
            {
                win.ShowInfo("截图中识别到的内容没有英文，暂时只支持英译中。");
            }
            else
            {
                _ = TranslateScreenshotAsync(win, ocrText);
            }
        }
        catch (Exception ex)
        {
            Logger.Error("截图翻译流程", ex);
            if (win != null && win.IsVisible) win.ShowInfo("截图翻译失败：" + ex.Message);
            else ShowToast("截图翻译失败：" + ex.Message, 3.0);
        }
        finally
        {
            bmp?.Dispose();
        }
    }

    private ScreenshotResultWindow OpenScreenshotResultWindow(System.Drawing.Rectangle anchorPx)
    {
        var win = new ScreenshotResultWindow(anchorPx);
        _screenshotResult = win;
        win.TranslateRequested += text => { _ = TranslateScreenshotAsync(win, text); };
        win.Closed += (_, _) =>
        {
            if (ReferenceEquals(_screenshotResult, win))
            {
                _screenshotResult = null;
                _screenshotCts?.Cancel();
                _screenshotCts = null;
            }
        };
        return win;
    }

    private async Task TranslateScreenshotAsync(ScreenshotResultWindow win, string rawText)
    {
        if (!win.IsVisible) return;
        string text = TextTools.NormalizeInput(rawText);
        if (text.Length == 0)
        {
            win.ShowInfo("没有可翻译的文本。");
            return;
        }
        if (!TextTools.ContainsEnglishLetters(text))
        {
            win.ShowInfo("当前内容里没有英文，暂时只支持英译中。");
            return;
        }

        _screenshotCts?.Cancel();
        var cts = new CancellationTokenSource();
        _screenshotCts = cts;
        win.BeginLoading();

        try
        {
            string result = await _service.TranslateAsync(text, cts.Token);
            if (cts != _screenshotCts || !win.IsVisible) return;
            win.ShowResult(result);
        }
        catch (OperationCanceledException)
        {
        }
        catch (TranslationException ex)
        {
            if (cts == _screenshotCts && win.IsVisible) win.ShowError(ex.Message);
        }
        catch (Exception ex)
        {
            Logger.Error("截图翻译", ex);
            if (cts == _screenshotCts && win.IsVisible) win.ShowError("翻译失败：" + ex.Message);
        }
    }

    // ---------------- 提示与退出 ----------------

    private void ShowToast(string message, double seconds = 2.4)
    {
        try
        {
            _toast?.Close();
        }
        catch { }

        var toast = new ToastWindow(message, seconds);
        _toast = toast;
        toast.Closed += (_, _) =>
        {
            if (ReferenceEquals(_toast, toast)) _toast = null;
        };
        toast.Show();
    }

    private void ExitApp()
    {
        if (_exiting) return;
        _exiting = true;

        try { HidePopup(); } catch { }
        try { _overlay?.Close(); } catch { }
        try { _screenshotResult?.Close(); } catch { }
        try { _settingsWindow?.Close(); } catch { }
        try { _toast?.Close(); } catch { }
        try { _ball?.Close(); } catch { }
        try { _mouseHook?.Dispose(); } catch { }
        try { _keyboardHook?.Dispose(); } catch { }
        try { _screenshotHotkey?.Dispose(); } catch { }
        try { _cache?.Save(); } catch { }
        try { _tray?.Dispose(); } catch { }
        try { _singleInstanceMutex?.ReleaseMutex(); } catch { }
        try { _singleInstanceMutex?.Dispose(); } catch { }

        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { _ball?.Close(); } catch { }
        try { _mouseHook?.Dispose(); } catch { }
        try { _keyboardHook?.Dispose(); } catch { }
        try { _screenshotHotkey?.Dispose(); } catch { }
        try { _tray?.Dispose(); } catch { }
        try { _singleInstanceMutex?.Dispose(); } catch { }
        base.OnExit(e);
    }
}