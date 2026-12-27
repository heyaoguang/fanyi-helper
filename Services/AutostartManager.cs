using System.Diagnostics;
using Microsoft.Win32;

namespace FanyiHelper;

public static class AutostartManager
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "FanyiHelper";

    public static string ExecutablePath
    {
        get
        {
            var path = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(path) &&
                !Path.GetFileNameWithoutExtension(path).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            {
                return path;
            }

            // 单文件发布时优先使用进程路径；极端情况下回退到程序目录。
            var fallback = Path.Combine(AppContext.BaseDirectory, "翻译助手.exe");
            return File.Exists(fallback) ? fallback : path ?? "";
        }
    }

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false);
            return key?.GetValue(ValueName) != null;
        }
        catch
        {
            return false;
        }
    }

    public static void Apply(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true)
                            ?? Registry.CurrentUser.CreateSubKey(RunKeyPath);
            if (key == null) return;
            if (enable)
            {
                var path = ExecutablePath;
                if (!string.IsNullOrEmpty(path))
                {
                    if (Path.GetFileNameWithoutExtension(path).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                    {
                        // 理论上不会走到，仅做保护
                        key.SetValue(ValueName, $"\"{path}\"");
                    }
                    else
                    {
                        key.SetValue(ValueName, $"\"{path}\"");
                    }
                }
            }
            else
            {
                key.DeleteValue(ValueName, false);
            }
        }
        catch
        {
            // 写注册表失败不使程序崩溃
        }
    }
}

public static class Logger
{
    private static readonly object Lock = new();
    private static string LogPath
    {
        get
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "FanyiHelper");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "error.log");
        }
    }

    public static void Error(string context, Exception ex)
    {
        try
        {
            lock (Lock)
            {
                File.AppendAllText(LogPath,
                    $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {context}: {ex.GetType().Name}: {ex.Message}\n");
            }
        }
        catch { }
    }
}