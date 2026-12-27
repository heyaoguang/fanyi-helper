using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;

namespace FanyiHelper;

public static class SelectionReader
{
    /// <summary>优先用 UI Automation 读取当前选区；失败则用模拟 Ctrl+C 的剪贴板兜底。</summary>
    public static async Task<SelectionResult?> TryReadAsync()
    {
        var uia = TryReadViaUia();
        if (uia != null && !string.IsNullOrWhiteSpace(uia.Text)) return uia;

        var text = await TryReadViaClipboardAsync();
        if (!string.IsNullOrWhiteSpace(text))
        {
            return new SelectionResult { Text = text.Trim(), BoundsPx = null };
        }
        return null;
    }

    private static SelectionResult? TryReadViaUia()
    {
        try
        {
            var focused = AutomationElement.FocusedElement;
            if (focused == null) return null;

            AutomationElement? current = focused;
            for (int depth = 0; depth < 6 && current != null; depth++)
            {
                try
                {
                    if (current.Current.IsPassword) return null;
                }
                catch { }

                try
                {
                    if (current.TryGetCurrentPattern(TextPattern.Pattern, out var patternObj) &&
                        patternObj is TextPattern textPattern)
                    {
                        var ranges = textPattern.GetSelection();
                        if (ranges == null || ranges.Length == 0) return null;

                        var sb = new StringBuilder();
                        System.Windows.Rect? union = null;
                        foreach (var range in ranges)
                        {
                            if (range == null) continue;
                            string part = range.GetText(50000) ?? "";
                            sb.Append(part);

                            try
                            {
                                var rects = range.GetBoundingRectangles();
                                if (rects != null)
                                {
                                    foreach (var r in rects)
                                    {
                                        if (r.Width <= 0 || r.Height <= 0) continue;
                                        union = union.HasValue ? System.Windows.Rect.Union(union.Value, r) : r;
                                    }
                                }
                            }
                            catch { }
                        }

                        string text = sb.ToString().Trim();
                        if (text.Length > 0)
                        {
                            return new SelectionResult { Text = text, BoundsPx = union };
                        }
                        return null;
                    }
                }
                catch { }

                try
                {
                    current = TreeWalker.ControlViewWalker.GetParent(current);
                }
                catch
                {
                    break;
                }
            }
        }
        catch
        {
            // UI Automation 在部分应用中不可用，走模拟复制
        }
        return null;
    }

    private sealed class ClipboardSnapshot
    {
        public System.Windows.IDataObject? Data { get; init; }
        public string? Text { get; init; }
        public bool HadData { get; init; }
    }

    private static ClipboardSnapshot CaptureClipboard()
    {
        try
        {
            bool hadData = false;
            string? text = null;
            System.Windows.IDataObject? clone = null;
            try
            {
                var data = System.Windows.Clipboard.GetDataObject();
                if (data != null)
                {
                    hadData = true;
                    var formats = data.GetFormats(false);
                    if (formats != null && formats.Length > 0)
                    {
                        var d = new DataObject();
                        foreach (var fmt in formats)
                        {
                            try
                            {
                                var obj = data.GetData(fmt, false);
                                if (obj != null) d.SetData(fmt, obj);
                            }
                            catch { }
                        }
                        clone = d;
                    }
                }
            }
            catch { }

            try
            {
                if (System.Windows.Clipboard.ContainsText())
                {
                    text = System.Windows.Clipboard.GetText();
                }
            }
            catch { }

            return new ClipboardSnapshot { Data = clone, Text = text, HadData = hadData };
        }
        catch
        {
            return new ClipboardSnapshot();
        }
    }

    private static void RestoreClipboard(ClipboardSnapshot snapshot)
    {
        try
        {
            if (snapshot.Data != null)
            {
                System.Windows.Clipboard.SetDataObject(snapshot.Data, true);
                return;
            }
            if (snapshot.HadData && snapshot.Text != null)
            {
                System.Windows.Clipboard.SetText(snapshot.Text);
                return;
            }
            if (!snapshot.HadData)
            {
                System.Windows.Clipboard.Clear();
            }
        }
        catch
        {
            // 恢复剪贴板失败不影响取词结果
        }
    }

    private static async Task<string?> TryReadViaClipboardAsync()
    {
        var snapshot = CaptureClipboard();
        uint before;
        try
        {
            before = GetClipboardSequenceNumber();
        }
        catch
        {
            before = 0;
        }

        try
        {
            SendCtrlC();
            string? result = null;
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 550)
            {
                await Task.Delay(18);
                uint now;
                try { now = GetClipboardSequenceNumber(); } catch { now = before + 1; }
                if (now != before)
                {
                    for (int i = 0; i < 4; i++)
                    {
                        try
                        {
                            if (System.Windows.Clipboard.ContainsText())
                            {
                                result = System.Windows.Clipboard.GetText();
                                if (!string.IsNullOrEmpty(result)) break;
                            }
                        }
                        catch { }
                        await Task.Delay(12);
                    }
                    break;
                }
            }

            // 稍微等目标程序完成复制动作后再恢复剪贴板
            await Task.Delay(25);
            RestoreClipboard(snapshot);
            return result;
        }
        catch (Exception)
        {
            RestoreClipboard(snapshot);
            return null;
        }
    }

    private static void SendCtrlC()
    {
        const byte VK_CONTROL = 0x11;
        const byte VK_C = 0x43;
        const uint KEYEVENTF_KEYUP = 0x0002;
        keybd_event(VK_CONTROL, 0, 0, UIntPtr.Zero);
        keybd_event(VK_C, 0, 0, UIntPtr.Zero);
        keybd_event(VK_C, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        keybd_event(VK_CONTROL, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
    }

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    [DllImport("user32.dll")]
    private static extern uint GetClipboardSequenceNumber();
}