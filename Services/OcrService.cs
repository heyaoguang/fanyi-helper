using System.Drawing;
using System.Runtime.InteropServices;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Security.Cryptography;

namespace FanyiHelper;

public sealed class OcrService
{
    private readonly OcrEngine _engine;

    public static string AvailableLanguages()
    {
        try
        {
            var tags = OcrEngine.AvailableRecognizerLanguages.Select(l => l.LanguageTag);
            return string.Join(", ", tags);
        }
        catch
        {
            return "";
        }
    }

    public OcrService()
    {
        _engine = CreateEnglishEngine()
                  ?? throw new InvalidOperationException(
                      "系统没有可用的英文 OCR 语言包。请在 Windows 设置 → 时间和语言 → 语言和区域 中为英语安装“光学字符识别”功能。");
    }

    private static OcrEngine? CreateEnglishEngine()
    {
        try
        {
            var en = new Language("en-US");
            var engine = OcrEngine.TryCreateFromLanguage(en);
            if (engine != null) return engine;
        }
        catch { }

        try
        {
            foreach (var lang in OcrEngine.AvailableRecognizerLanguages)
            {
                if (lang.LanguageTag.StartsWith("en", StringComparison.OrdinalIgnoreCase))
                {
                    var e = OcrEngine.TryCreateFromLanguage(lang);
                    if (e != null) return e;
                }
            }
        }
        catch { }

        try { return OcrEngine.TryCreateFromUserProfileLanguages(); } catch { return null; }
    }

    public async Task<string> RecognizeAsync(Bitmap bitmap)
    {
        int w = bitmap.Width, h = bitmap.Height;
        var bytes = ScreenCaptureHelper.ToBgraBytes(bitmap);
        var ibuffer = CryptographicBuffer.CreateFromByteArray(bytes);
        using var softwareBitmap = SoftwareBitmap.CreateCopyFromBuffer(
            ibuffer, BitmapPixelFormat.Bgra8, w, h, BitmapAlphaMode.Premultiplied);

        var result = await _engine.RecognizeAsync(softwareBitmap);
        var lines = new List<string>();
        if (result != null)
        {
            foreach (var line in result.Lines)
            {
                var text = (line.Text ?? "").Trim();
                if (text.Length > 0) lines.Add(text);
            }
        }
        return string.Join("\n", lines);
    }
}