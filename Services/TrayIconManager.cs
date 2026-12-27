using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace FanyiHelper;

public sealed class TrayIconManager : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;
    private readonly ToolStripMenuItem _toggleItem;
    private readonly ToolStripMenuItem _screenshotItem;
    private readonly ToolStripMenuItem _settingsItem;
    private readonly ToolStripMenuItem _autoStartItem;
    private readonly ToolStripMenuItem _showBallItem;
    private readonly ToolStripMenuItem _clearCacheItem;
    private readonly ToolStripMenuItem _aboutItem;
    private readonly ToolStripMenuItem _exitItem;
    private readonly System.Windows.Threading.Dispatcher _dispatcher;

    public event Action? ToggleTranslationRequested;
    public event Action? ScreenshotRequested;
    public event Action? SettingsRequested;
    public event Action? AutoStartToggleRequested;
    public event Action? ShowBallToggleRequested;
    public event Action? ClearCacheRequested;
    public event Action? AboutRequested;
    public event Action? ExitRequested;

    public TrayIconManager()
    {
        _dispatcher = System.Windows.Application.Current.Dispatcher;
        var font = new Font("Microsoft YaHei UI", 9f);
        _menu = new ContextMenuStrip
        {
            ShowImageMargin = false,
            Font = font,
            Padding = new Padding(2, 4, 2, 4)
        };

        _toggleItem = new ToolStripMenuItem("划词翻译", null, (_, _) => Raise(ToggleTranslationRequested));
        _screenshotItem = new ToolStripMenuItem("截图翻译（框选）", null, (_, _) => Raise(ScreenshotRequested));
        _settingsItem = new ToolStripMenuItem("打开设置…", null, (_, _) => Raise(SettingsRequested));
        _autoStartItem = new ToolStripMenuItem("开机自启", null, (_, _) => Raise(AutoStartToggleRequested));
        _showBallItem = new ToolStripMenuItem("显示悬浮球", null, (_, _) => Raise(ShowBallToggleRequested));
        _clearCacheItem = new ToolStripMenuItem("清除翻译缓存", null, (_, _) => Raise(ClearCacheRequested));
        _aboutItem = new ToolStripMenuItem("关于翻译助手", null, (_, _) => Raise(AboutRequested));
        _exitItem = new ToolStripMenuItem("退出", null, (_, _) => Raise(ExitRequested));

        foreach (var item in new[] { _toggleItem, _screenshotItem, _settingsItem, _autoStartItem, _showBallItem, _clearCacheItem, _aboutItem, _exitItem })
        {
            item.Padding = new Padding(2, 3, 2, 3);
        }

        _menu.Items.Add(_toggleItem);
        _menu.Items.Add(_screenshotItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(_settingsItem);
        _menu.Items.Add(_autoStartItem);
        _menu.Items.Add(_showBallItem);
        _menu.Items.Add(_clearCacheItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(_aboutItem);
        _menu.Items.Add(_exitItem);

        _notifyIcon = new NotifyIcon
        {
            Icon = LoadAppIcon(),
            Text = "翻译助手 - 划词翻译与截图翻译",
            ContextMenuStrip = _menu,
            Visible = true
        };
        _notifyIcon.DoubleClick += (_, _) => Raise(SettingsRequested);
    }

    private static Icon LoadAppIcon()
    {
        try
        {
            // 单文件发布时 Assets 不会散落在 exe 旁边，优先从内嵌资源里读取多尺寸图标。
            var res = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"));
            if (res?.Stream != null)
            {
                using var stream = res.Stream;
                using var ms = new MemoryStream();
                stream.CopyTo(ms);
                ms.Position = 0;
                return new Icon(ms);
            }
        }
        catch { }

        try
        {
            string ico = Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico");
            if (File.Exists(ico)) return new Icon(ico);
        }
        catch { }

        try
        {
            var exe = AutostartManager.ExecutablePath;
            if (!string.IsNullOrEmpty(exe) && File.Exists(exe))
            {
                var icon = Icon.ExtractAssociatedIcon(exe);
                if (icon != null) return icon;
            }
        }
        catch { }

        return SystemIcons.Application;
    }

    private void Raise(Action? handler)
    {
        if (handler == null) return;
        if (_dispatcher.CheckAccess())
        {
            handler();
        }
        else
        {
            _dispatcher.BeginInvoke(new Action(handler));
        }
    }

    public void UpdateState(bool translationEnabled, bool showBall, bool autoStart)
    {
        if (_dispatcher.CheckAccess())
        {
            ApplyState(translationEnabled, showBall, autoStart);
        }
        else
        {
            _dispatcher.BeginInvoke(new Action(() => ApplyState(translationEnabled, showBall, autoStart)));
        }
    }

    private void ApplyState(bool translationEnabled, bool showBall, bool autoStart)
    {
        _toggleItem.Checked = translationEnabled;
        _toggleItem.Text = translationEnabled ? "划词翻译（已开启）" : "划词翻译（已关闭）";
        _showBallItem.Checked = showBall;
        _autoStartItem.Checked = autoStart;
    }

    public void ShowBalloonTip(string title, string text)
    {
        try
        {
            _notifyIcon.ShowBalloonTip(2500, title, text, ToolTipIcon.Info);
        }
        catch { }
    }

    public void Dispose()
    {
        try
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _menu.Dispose();
        }
        catch { }
    }
}