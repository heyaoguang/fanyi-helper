using System.Text;

namespace FanyiHelper;

public static class TextTools
{
    public static bool ContainsEnglishLetters(string? text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        foreach (var c in text)
        {
            if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z')) return true;
        }
        return false;
    }

    public static string NormalizeInput(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var t = text.Replace("\r\n", "\n").Replace('\r', '\n');
        // 去掉首尾空白，但保留段落内部换行
        return t.Trim();
    }

    public static string Sha256Hex(string text)
    {
        var bytes = System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    /// <summary>把超长文本按句子/换行切成不超过 maxChars 的块。</summary>
    public static List<string> SplitLongText(string text, int maxChars = 4500)
    {
        var result = new List<string>();
        if (text.Length <= maxChars)
        {
            result.Add(text);
            return result;
        }

        int pos = 0;
        while (pos < text.Length)
        {
            int remaining = text.Length - pos;
            int take = Math.Min(maxChars, remaining);
            if (pos + take < text.Length)
            {
                // 尽量在句子或换行处断开
                int minCut = pos + Math.Max(maxChars / 2, 1);
                int cut = -1;
                for (int i = pos + take - 1; i >= minCut; i--)
                {
                    char c = text[i];
                    if (c == '\n' || c == '.' || c == '!' || c == '?' || c == ';' || c == '。' || c == '！' || c == '？')
                    {
                        cut = i + 1;
                        break;
                    }
                }
                if (cut < 0)
                {
                    for (int i = pos + take - 1; i >= minCut; i--)
                    {
                        if (char.IsWhiteSpace(text[i])) { cut = i + 1; break; }
                    }
                }
                if (cut > pos) take = cut - pos;
            }

            var chunk = text.Substring(pos, take).Trim();
            if (!string.IsNullOrEmpty(chunk)) result.Add(chunk);
            pos += take;
            while (pos < text.Length && char.IsWhiteSpace(text[pos]) && text[pos] != '\n') pos++;
        }

        if (result.Count == 0) result.Add(text);
        return result;
    }
}