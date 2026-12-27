using System.Text.Json;

namespace FanyiHelper;

public sealed class TranslationCache
{
    private readonly string _path;
    private readonly object _lock = new();
    private Dictionary<string, CacheEntry> _entries = new();
    private bool _dirty;

    private sealed class CacheEntry
    {
        public string Translation { get; set; } = "";
        public DateTime SavedAt { get; set; } = DateTime.UtcNow;
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public int Count
    {
        get { lock (_lock) return _entries.Count; }
    }

    public TranslationCache(string path)
    {
        _path = path;
        Load();
    }

    private void Load()
    {
        try
        {
            if (File.Exists(_path))
            {
                var json = File.ReadAllText(_path);
                var loaded = JsonSerializer.Deserialize<Dictionary<string, CacheEntry>>(json, JsonOptions);
                if (loaded != null) _entries = loaded;
            }
        }
        catch
        {
            _entries = new Dictionary<string, CacheEntry>();
        }
    }

    public bool TryGet(string sourceText, out string translation)
    {
        var key = TextTools.Sha256Hex(sourceText);
        lock (_lock)
        {
            if (_entries.TryGetValue(key, out var entry) && !string.IsNullOrEmpty(entry.Translation))
            {
                translation = entry.Translation;
                return true;
            }
        }
        translation = "";
        return false;
    }

    public void Set(string sourceText, string translation)
    {
        if (string.IsNullOrEmpty(sourceText) || string.IsNullOrEmpty(translation)) return;
        var key = TextTools.Sha256Hex(sourceText);
        lock (_lock)
        {
            _entries[key] = new CacheEntry { Translation = translation, SavedAt = DateTime.UtcNow };
            if (_entries.Count > 2000)
            {
                // 简单修剪：丢掉最早的一部分（按保存时间）
                var keep = _entries.OrderByDescending(kv => kv.Value.SavedAt).Take(1500).ToDictionary(kv => kv.Key, kv => kv.Value);
                _entries = keep;
            }
            _dirty = true;
        }
        Save();
    }

    public void Clear()
    {
        lock (_lock)
        {
            _entries.Clear();
            _dirty = true;
        }
        Save();
    }

    public void Save()
    {
        try
        {
            string? json = null;
            lock (_lock)
            {
                if (!_dirty) return;
                json = JsonSerializer.Serialize(_entries, JsonOptions);
                _dirty = false;
            }
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, json);
            File.Move(tmp, _path, overwrite: true);
        }
        catch
        {
            // 缓存写入失败不影响翻译结果
        }
    }
}