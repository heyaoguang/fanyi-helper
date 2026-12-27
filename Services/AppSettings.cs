using System.Text.Json.Serialization;
using System.Text.Json;

namespace FanyiHelper;

public sealed class SelectionResult
{
    public string Text { get; init; } = "";
    /// <summary>UI Automation 返回的选区矩形，单位为屏幕物理像素。</summary>
    public System.Windows.Rect? BoundsPx { get; init; }
}

public sealed class TranslationException : Exception
{
    public TranslationException(string message) : base(message) { }
    public TranslationException(string message, Exception inner) : base(message, inner) { }
}

public sealed class AppSettings
{
    public string DeepSeekApiKeyProtected { get; set; } = "";

    [JsonIgnore]
    public string DeepSeekApiKey { get; set; } = "";

    public bool TranslationEnabled { get; set; } = true;
    public bool ShowBall { get; set; } = true;
    public double? BallLeft { get; set; }
    public double? BallTop { get; set; }
    public bool CacheEnabled { get; set; } = true;
    public bool AutoStart { get; set; } = false;
    public bool FirstRunCompleted { get; set; } = false;
}

public static class SecretProtector
{
    public static string Protect(string plain)
    {
        if (string.IsNullOrEmpty(plain)) return "";
        try
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes(plain);
            var enc = System.Security.Cryptography.ProtectedData.Protect(
                bytes, null, System.Security.Cryptography.DataProtectionScope.CurrentUser);
            return Convert.ToBase64String(enc);
        }
        catch
        {
            return "";
        }
    }

    public static string Unprotect(string protectedBase64)
    {
        if (string.IsNullOrEmpty(protectedBase64)) return "";
        try
        {
            var enc = Convert.FromBase64String(protectedBase64);
            var bytes = System.Security.Cryptography.ProtectedData.Unprotect(
                enc, null, System.Security.Cryptography.DataProtectionScope.CurrentUser);
            return System.Text.Encoding.UTF8.GetString(bytes);
        }
        catch
        {
            return "";
        }
    }
}

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public string DataDir { get; }
    public string SettingsPath => Path.Combine(DataDir, "settings.json");
    public string CachePath => Path.Combine(DataDir, "cache.json");

    public SettingsStore()
    {
        DataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "FanyiHelper");
        Directory.CreateDirectory(DataDir);
    }

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                var s = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
                s.DeepSeekApiKey = SecretProtector.Unprotect(s.DeepSeekApiKeyProtected);
                return s;
            }
        }
        catch
        {
            // 配置损坏时回到默认值，不影响启动
        }
        return new AppSettings();
    }

    public void Save(AppSettings settings)
    {
        try
        {
            settings.DeepSeekApiKeyProtected = SecretProtector.Protect(settings.DeepSeekApiKey ?? "");
            var json = JsonSerializer.Serialize(settings, JsonOptions);
            var tmp = SettingsPath + ".tmp";
            File.WriteAllText(tmp, json);
            File.Move(tmp, SettingsPath, overwrite: true);
        }
        catch
        {
            // 忽略保存失败的细节，下次保存会重试
        }
    }
}