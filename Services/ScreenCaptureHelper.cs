using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace FanyiHelper;

public static class ScreenCaptureHelper
{
    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    public const int SM_XVIRTUALSCREEN = 76;
    public const int SM_YVIRTUALSCREEN = 77;
    public const int SM_CXVIRTUALSCREEN = 78;
    public const int SM_CYVIRTUALSCREEN = 79;

    public static Bitmap Capture(System.Drawing.Rectangle rectPx)
    {
        if (rectPx.Width <= 0 || rectPx.Height <= 0)
            throw new ArgumentException("截图区域为空");

        var bmp = new Bitmap(rectPx.Width, rectPx.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.CopyFromScreen(rectPx.X, rectPx.Y, 0, 0, rectPx.Size, CopyPixelOperation.SourceCopy);
        }
        return bmp;
    }

    /// <summary>按物理像素截取整个虚拟桌面（多显示器时覆盖所有屏幕）。</summary>
    public static Bitmap CaptureVirtualScreen(out System.Drawing.Rectangle boundsPx)
    {
        int x = GetSystemMetrics(SM_XVIRTUALSCREEN);
        int y = GetSystemMetrics(SM_YVIRTUALSCREEN);
        int w = GetSystemMetrics(SM_CXVIRTUALSCREEN);
        int h = GetSystemMetrics(SM_CYVIRTUALSCREEN);
        if (w <= 0 || h <= 0)
        {
            x = 0; y = 0;
            w = GetSystemMetrics(0);
            h = GetSystemMetrics(1);
        }
        boundsPx = new System.Drawing.Rectangle(x, y, Math.Max(1, w), Math.Max(1, h));
        return Capture(boundsPx);
    }

    /// <summary>把 Bitmap 转成 WPF 可显示的 BitmapSource（用于截图遮罩层的冻结背景）。</summary>
    public static BitmapSource ToBitmapSource(Bitmap bmp)
    {
        IntPtr hBitmap = bmp.GetHbitmap();
        try
        {
            var source = Imaging.CreateBitmapSourceFromHBitmap(
                hBitmap, IntPtr.Zero, System.Windows.Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        finally
        {
            DeleteObject(hBitmap);
        }
    }

    /// <summary>把 32bppArgb 位图转成 BGRA 字节数组（Windows OCR 需要）。</summary>
    public static byte[] ToBgraBytes(Bitmap bmp)
    {
        int w = bmp.Width, h = bmp.Height;
        var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int stride = data.Stride;
            int rowBytes = w * 4;
            var bytes = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
            {
                Marshal.Copy(data.Scan0 + y * stride, bytes, y * rowBytes, rowBytes);
            }
            return bytes;
        }
        finally
        {
            bmp.UnlockBits(data);
        }
    }
}