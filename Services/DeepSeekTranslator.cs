using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace FanyiHelper;

/// <summary>DeepSeek 大模型翻译（OpenAI 兼容的 chat/completions 接口）。</summary>
public sealed class DeepSeekTranslator
{
    private const string Endpoint = "https://api.deepseek.com/chat/completions";
    private const string Model = "deepseek-flash";
    private const int MaxChunkChars = 3600;

    private const string SystemPrompt =
        "你是一名专业、准确的英译中翻译引擎。请把用户发来的英文内容翻译成自然流畅的简体中文。\n" +
        "规则：\n" +
        "1. 只输出译文，不要解释、不要复述原文、不要加引号或“译文：”之类的前缀。\n" +
        "2. 单词或短语给出最贴切的中文释义；句子和段落保持原意、语气和行文顺序。\n" +
        "3. 保留数字、单位、代码、命令、URL、邮箱、型号和专有名称，必要时在其后用括号保留原文。\n" +
        "4. 不添加原文没有的信息，不回答问题，只做翻译。";

    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(45)
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly string _apiKey;

    public DeepSeekTranslator(string apiKey)
    {
        _apiKey = (apiKey ?? "").Trim();
    }

    public async Task<string> TranslateAsync(string text, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_apiKey))
        {
            throw new TranslationException("还没有配置翻译 API Key。请右键点击右下角托盘图标 → 打开设置，填写 API Key。");
        }
        if (string.IsNullOrWhiteSpace(text)) return "";

        var chunks = TextTools.SplitLongText(text, MaxChunkChars);
        var translations = new List<string>();
        foreach (var chunk in chunks)
        {
            ct.ThrowIfCancellationRequested();
            var translated = await TranslateChunkAsync(chunk, ct).ConfigureAwait(false);
            translations.Add(translated);
        }
        return string.Join("\n", translations);
    }

    private async Task<string> TranslateChunkAsync(string chunk, CancellationToken ct)
    {
        var payload = new
        {
            model = Model,
            messages = new object[]
            {
                new { role = "system", content = SystemPrompt },
                new { role = "user", content = chunk }
            },
            temperature = 0,
            stream = false,
            thinking = new { type = "disabled" },
            max_tokens = 4096
        };
        var bodyJson = JsonSerializer.Serialize(payload, JsonOptions);

        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
        request.Content = new StringContent(bodyJson, Encoding.UTF8, "application/json");

        HttpResponseMessage response;
        try
        {
            response = await Http.SendAsync(request, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TranslationException("在线翻译超时，请检查网络后重试。");
        }
        catch (HttpRequestException ex)
        {
            throw new TranslationException("无法连接在线翻译服务，请检查网络连接后重试。", ex);
        }

        using (response)
        {
            var responseText = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            JsonDocument doc;
            try
            {
                doc = JsonDocument.Parse(responseText);
            }
            catch (Exception)
            {
                if (!response.IsSuccessStatusCode)
                {
                    throw new TranslationException(MapStatusMessage((int)response.StatusCode, ""));
                }
                throw new TranslationException($"翻译服务返回了无法解析的结果（HTTP {(int)response.StatusCode}）。");
            }

            using (doc)
            {
                var root = doc.RootElement;

                if (!response.IsSuccessStatusCode)
                {
                    string message = "";
                    string type = "";
                    if (root.TryGetProperty("error", out var err) && err.ValueKind == JsonValueKind.Object)
                    {
                        if (err.TryGetProperty("message", out var m)) message = m.ToString();
                        if (err.TryGetProperty("type", out var t)) type = t.ToString();
                    }
                    throw new TranslationException(MapStatusMessage((int)response.StatusCode, message, type));
                }

                if (root.TryGetProperty("choices", out var choices) &&
                    choices.ValueKind == JsonValueKind.Array &&
                    choices.GetArrayLength() > 0)
                {
                    var first = choices[0];
                    if (first.TryGetProperty("message", out var msg) &&
                        msg.ValueKind == JsonValueKind.Object &&
                        msg.TryGetProperty("content", out var content) &&
                        content.ValueKind == JsonValueKind.String)
                    {
                        var result = CleanResult(content.GetString() ?? "");
                        if (!string.IsNullOrWhiteSpace(result)) return result;
                    }
                }

                throw new TranslationException("翻译服务返回结果为空，请稍后重试。");
            }
        }
    }

    private static string CleanResult(string raw)
    {
        var text = (raw ?? "").Trim();
        foreach (var prefix in new[] { "译文：", "译文:", "翻译：", "翻译:" })
        {
            if (text.StartsWith(prefix, StringComparison.Ordinal))
            {
                text = text.Substring(prefix.Length).TrimStart();
                break;
            }
        }
        return text.Trim();
    }

    private static string MapStatusMessage(int status, string message, string type = "")
    {
        if (status == 401 || status == 403)
        {
            return "API Key 无效、已失效或没有权限，请检查设置中的 API Key 是否正确。" + (string.IsNullOrWhiteSpace(message) ? "" : $"（{message}）");
        }
        if (status == 402)
        {
            return "翻译服务账户余额不足，请到服务商官网充值后再试。";
        }
        if (status == 429)
        {
            return "请求过于频繁或额度受限，请稍后再试。";
        }
        if (status == 400 || status == 422)
        {
            var detail = string.IsNullOrWhiteSpace(message) ? "请检查网络或稍后重试" : message;
            return $"翻译请求参数错误：{detail}";
        }
        if (status >= 500)
        {
            return "翻译服务暂时不可用，请稍后重试。";
        }
        if (!string.IsNullOrWhiteSpace(message))
        {
            return $"翻译失败：{message}" + (string.IsNullOrWhiteSpace(type) ? "" : $"（{type}）");
        }
        return $"翻译请求失败（HTTP {status}）。";
    }
}

public sealed class TranslationService
{
    private readonly AppSettings _settings;
    private readonly TranslationCache _cache;

    public TranslationService(AppSettings settings, TranslationCache cache)
    {
        _settings = settings;
        _cache = cache;
    }

    public TranslationCache Cache => _cache;

    public async Task<string> TranslateAsync(string rawText, CancellationToken ct)
    {
        var text = TextTools.NormalizeInput(rawText);
        if (string.IsNullOrWhiteSpace(text)) throw new TranslationException("没有可翻译的文本。");

        if (_settings.CacheEnabled && _cache.TryGet(text, out var cached))
        {
            return cached;
        }

        var translator = new DeepSeekTranslator(_settings.DeepSeekApiKey);
        var result = await translator.TranslateAsync(text, ct);
        if (string.IsNullOrWhiteSpace(result)) throw new TranslationException("翻译结果为空，请稍后重试。");

        if (_settings.CacheEnabled)
        {
            _cache.Set(text, result);
        }
        return result;
    }

    /// <summary>用界面上临时输入的 API Key 测试连接，不读写缓存。</summary>
    public static async Task<string> TestAsync(string apiKey, CancellationToken ct)
    {
        var translator = new DeepSeekTranslator(apiKey);
        return await translator.TranslateAsync("Hello world", ct);
    }
}