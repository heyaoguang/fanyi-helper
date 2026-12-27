using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace FanyiHelper;

/// <summary>
/// 全局快捷键 F9（只在调用方明确注册时生效，不注册就不占用该按键）。
/// 使用独立的隐藏消息窗口接收 WM_HOTKEY，不依赖主窗口焦点。
/// </summary>
public sealed class GlobalHotkey : IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const uint MOD_NOREPEAT = 0x4000;
    private const uint VK_F9 = 0x78;
    private const int HotkeyId = 0xF901;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private HwndSource? _source;
    private bool _registered;
    private bool _disposed;

    public event Action? Pressed;

    public bool IsRegistered => _registered;

    public bool Register()
    {
        if (_disposed) return false;
        if (_registered) return true;

        EnsureMessageWindow();
        if (_source == null) return false;

        bool ok = RegisterHotKey(_source.Handle, HotkeyId, MOD_NOREPEAT, VK_F9);
        _registered = ok;
        return ok;
    }

    public void Unregister()
    {
        if (!_registered) return;
        try
        {
            if (_source != null && !_source.IsDisposed)
                UnregisterHotKey(_source.Handle, HotkeyId);
        }
        catch { }
        _registered = false;
    }

    private void EnsureMessageWindow()
    {
        if (_source != null && !_source.IsDisposed) return;

        var parameters = new HwndSourceParameters("FanyiHelper.HotkeyWindow")
        {
            Width = 0,
            Height = 0,
            PositionX = 0,
            PositionY = 0,
            WindowStyle = 0,
            ExtendedWindowStyle = NativeMethods.WS_EX_TOOLWINDOW,
            // HWND_MESSAGE：只接收消息，不在任务栏/Alt+Tab 中出现。
            ParentWindow = new IntPtr(-3)
        };
        _source = new HwndSource(parameters);
        _source.AddHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            handled = true;
            Pressed?.Invoke();
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Unregister();
        try { _source?.Dispose(); } catch { }
        _source = null;
    }
}