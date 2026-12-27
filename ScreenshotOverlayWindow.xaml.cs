using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace FanyiHelper;

public partial class ScreenshotOverlayWindow : Window
{
    private bool _dragging;
    private bool _finished;
    private System.Windows.Point _start;
    private System.Windows.Point _current;
    private bool _hasSelection;

    public event Action<System.Drawing.Rectangle>? SelectionCompleted;
    public event Action? Cancelled;

    public ScreenshotOverlayWindow(BitmapSource backdrop)
    {
        InitializeComponent();
        BackdropImage.Source = backdrop;
        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        RootCanvas.Width = Width;
        RootCanvas.Height = Height;
        BackdropImage.Width = Width;
        BackdropImage.Height = Height;
        Canvas.SetLeft(BackdropImage, 0);
        Canvas.SetTop(BackdropImage, 0);
        UpdateDim(null);
        CenterHint();
        Activate();
        Focus();
    }

    private void CenterHint()
    {
        HintBadge.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double w = RootCanvas.Width;
        double x = Math.Max(10, (w - HintBadge.DesiredSize.Width) / 2);
        Canvas.SetLeft(HintBadge, x);
        Canvas.SetTop(HintBadge, 26);
    }

    private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (RootCanvas == null) return;
        RootCanvas.Width = Width;
        RootCanvas.Height = Height;
        BackdropImage.Width = Width;
        BackdropImage.Height = Height;
        UpdateDim(_hasSelection ? new Rect(_start, _current) : null);
        CenterHint();
    }

    private System.Windows.Point ClampPoint(System.Windows.Point p)
    {
        return new System.Windows.Point(
            Math.Min(Math.Max(p.X, 0), Math.Max(0, RootCanvas.Width)),
            Math.Min(Math.Max(p.Y, 0), Math.Max(0, RootCanvas.Height)));
    }

    private void RootCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_finished) return;
        _start = ClampPoint(e.GetPosition(RootCanvas));
        _current = _start;
        _dragging = true;
        _hasSelection = true;
        HintBadge.Visibility = Visibility.Collapsed;
        // 必须由 RootCanvas 捕获鼠标：若调用 Window.CaptureMouse()，后续 Move/Up 会被路由到 Window，
        // RootCanvas 上的 MouseMove / MouseLeftButtonUp 不会触发。
        RootCanvas.CaptureMouse();
        UpdateSelection(_start, _current);
        e.Handled = true;
    }

    private void RootCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging) return;
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            _dragging = false;
            RootCanvas.ReleaseMouseCapture();
            return;
        }
        _current = ClampPoint(e.GetPosition(RootCanvas));
        UpdateSelection(_start, _current);
        e.Handled = true;
    }

    private void RootCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        RootCanvas.ReleaseMouseCapture();
        _current = ClampPoint(e.GetPosition(RootCanvas));
        var sel = new Rect(_start, _current);
        if (sel.Width < 5 || sel.Height < 5)
        {
            // 太小的拖动当作误触，回到等待框选状态
            _hasSelection = false;
            SelectionBorder.Visibility = Visibility.Collapsed;
            SizeBadge.Visibility = Visibility.Collapsed;
            HintBadge.Visibility = Visibility.Visible;
            UpdateDim(null);
            e.Handled = true;
            return;
        }

        UpdateSelection(_start, _current);
        var tl = PointToScreen(new System.Windows.Point(sel.Left, sel.Top));
        var br = PointToScreen(new System.Windows.Point(sel.Right, sel.Bottom));
        var px = new System.Drawing.Rectangle(
            (int)Math.Round(tl.X),
            (int)Math.Round(tl.Y),
            Math.Max(1, (int)Math.Round(br.X - tl.X)),
            Math.Max(1, (int)Math.Round(br.Y - tl.Y)));

        _finished = true;
        SelectionCompleted?.Invoke(px);
        e.Handled = true;
    }

    private void RootCanvas_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        Cancel();
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Cancel();
        }
    }

    private void Cancel()
    {
        if (_finished) return;
        _finished = true;
        RootCanvas.ReleaseMouseCapture();
        Cancelled?.Invoke();
    }

    private void UpdateSelection(System.Windows.Point p1, System.Windows.Point p2)
    {
        var sel = new Rect(p1, p2);
        if (sel.Width <= 0 || sel.Height <= 0)
        {
            SelectionBorder.Visibility = Visibility.Collapsed;
            SizeBadge.Visibility = Visibility.Collapsed;
            UpdateDim(null);
            return;
        }

        Canvas.SetLeft(SelectionBorder, sel.Left);
        Canvas.SetTop(SelectionBorder, sel.Top);
        SelectionBorder.Width = sel.Width;
        SelectionBorder.Height = sel.Height;
        SelectionBorder.Visibility = Visibility.Visible;

        SizeText.Text = $"{Math.Round(sel.Width)} × {Math.Round(sel.Height)}";
        SizeBadge.Visibility = Visibility.Visible;
        double badgeTop = sel.Top - 30;
        if (badgeTop < 4) badgeTop = sel.Top + 6;
        double badgeLeft = sel.Left;
        if (badgeLeft + 110 > RootCanvas.Width) badgeLeft = Math.Max(4, RootCanvas.Width - 110);
        Canvas.SetLeft(SizeBadge, badgeLeft);
        Canvas.SetTop(SizeBadge, badgeTop);

        UpdateDim(sel);
    }

    private void UpdateDim(Rect? sel)
    {
        double w = RootCanvas.Width, h = RootCanvas.Height;
        if (w <= 0 || h <= 0) return;

        if (!sel.HasValue)
        {
            SetRect(DimTop, 0, 0, w, h);
            SetRect(DimBottom, 0, 0, 0, 0);
            SetRect(DimLeft, 0, 0, 0, 0);
            SetRect(DimRight, 0, 0, 0, 0);
            return;
        }

        var r = sel.Value;
        double l = Math.Clamp(r.Left, 0, w);
        double t = Math.Clamp(r.Top, 0, h);
        double right = Math.Clamp(r.Right, 0, w);
        double bottom = Math.Clamp(r.Bottom, 0, h);

        SetRect(DimTop, 0, 0, w, t);
        SetRect(DimBottom, 0, bottom, w, Math.Max(0, h - bottom));
        SetRect(DimLeft, 0, t, l, Math.Max(0, bottom - t));
        SetRect(DimRight, right, t, Math.Max(0, w - right), Math.Max(0, bottom - t));
    }

    private static void SetRect(System.Windows.Shapes.Rectangle rect, double x, double y, double w, double h)
    {
        Canvas.SetLeft(rect, x);
        Canvas.SetTop(rect, y);
        rect.Width = Math.Max(0, w);
        rect.Height = Math.Max(0, h);
    }
}