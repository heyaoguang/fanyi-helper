using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace FanyiHelper;

public partial class FloatingBallWindow : Window
{
    private readonly App _app;
    private readonly ImageSource _ballOnImage;
    private readonly ImageSource _ballOffImage;
    private bool _dragging;
    private bool _moved;
    private System.Drawing.Point _dragStartPx;
    private double _startLeft;
    private double _startTop;
    private double _dpiScale = 1.0;

    public FloatingBallWindow(App app)
    {
        InitializeComponent();
        _app = app;
        _ballOnImage = new BitmapImage(new Uri("pack://application:,,,/Assets/ball_on.png"));
        _ballOffImage = new BitmapImage(new Uri("pack://application:,,,/Assets/ball_off.png"));
        MouseLeftButtonDown += OnMouseLeftButtonDown;
        MouseMove += OnMouseMove;
        MouseLeftButtonUp += OnMouseLeftButtonUp;
        MouseRightButtonUp += OnMouseRightButtonUp;
        LostMouseCapture += (_, _) => { _dragging = false; };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        // 点击悬浮球时不抢走当前窗口焦点：既避免打断正在阅读/选词的网页，
        // 也避免右键时网页因失焦先把下拉框收起来。
        int exStyle = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
        NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE,
            exStyle | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW);

        var source = HwndSource.FromHwnd(hwnd);
        source?.AddHook(BallWndProc);
    }

    private IntPtr BallWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_MOUSEACTIVATE)
        {
            handled = true;
            return new IntPtr(NativeMethods.MA_NOACTIVATE);
        }
        return IntPtr.Zero;
    }

    public void InitializePosition()
    {
        var s = _app.Settings;
        // SystemParameters.WorkArea 是 WPF 的 DIP 坐标（与 Window.Left/Top 一致）；
        // WinForms Screen.WorkingArea 在 PerMonitorV2 进程里是物理像素，高 DPI 下会错位。
        var work = SystemParameters.WorkArea;
        double defaultLeft = work.Right - 88;
        double defaultTop = work.Bottom - 130;

        double left = s.BallLeft ?? defaultLeft;
        double top = s.BallTop ?? defaultTop;
        left = ClampLeft(left);
        top = ClampTop(top);
        Left = left;
        Top = top;
    }

    private double ClampLeft(double left)
    {
        double min = SystemParameters.VirtualScreenLeft;
        double max = SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - Width;
        if (max < min) max = min;
        return Math.Min(Math.Max(left, min), max);
    }

    private double ClampTop(double top)
    {
        double min = SystemParameters.VirtualScreenTop;
        double max = SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - Height;
        if (max < min) max = min;
        return Math.Min(Math.Max(top, min), max);
    }

    public void ResetPosition()
    {
        var work = SystemParameters.WorkArea;
        Left = ClampLeft(work.Right - 88);
        Top = ClampTop(work.Bottom - 130);
        SavePosition();
    }

    public void SavePosition()
    {
        _app.Settings.BallLeft = Left;
        _app.Settings.BallTop = Top;
        _app.SaveSettings();
    }

    public void UpdateState(bool enabled)
    {
        BallImage.Source = enabled ? _ballOnImage : _ballOffImage;
        BallShadow.Color = enabled ? Color.FromRgb(37, 99, 235) : Color.FromRgb(71, 85, 105);
        BallShadow.Opacity = enabled ? 0.38 : 0.26;
        ToolTip = enabled
            ? "划词翻译：已开启\nF9：框选截图翻译\n左键单击：关闭划词翻译\n右键单击：框选截图翻译\n按住左键拖动：移动位置"
            : "划词翻译：已关闭\n左键单击：开启划词翻译\nF9：开启后可用于截图翻译\n右键单击：框选截图翻译\n按住左键拖动：移动位置";
    }

    private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragging = true;
        _moved = false;
        _dragStartPx = NativeMethods.GetCursorPosition();
        _startLeft = Left;
        _startTop = Top;
        var dpi = VisualTreeHelper.GetDpi(this);
        _dpiScale = dpi.DpiScaleX <= 0 ? 1.0 : dpi.DpiScaleX;
        CaptureMouse();
        e.Handled = true;
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging) return;
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            _dragging = false;
            ReleaseMouseCapture();
            return;
        }

        var cur = NativeMethods.GetCursorPosition();
        int dx = cur.X - _dragStartPx.X;
        int dy = cur.Y - _dragStartPx.Y;
        if (!_moved && dx * dx + dy * dy >= 16) _moved = true;
        if (_moved)
        {
            Left = ClampLeft(_startLeft + dx / _dpiScale);
            Top = ClampTop(_startTop + dy / _dpiScale);
        }
        e.Handled = true;
    }

    private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        ReleaseMouseCapture();
        if (_moved)
        {
            SavePosition();
        }
        else
        {
            _app.ToggleTranslation();
        }
        e.Handled = true;
    }

    private void OnMouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        _app.StartScreenshotMode();
    }
}