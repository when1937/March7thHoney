using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace HsrStudio.Core;

/// <summary>AI 接入配置（exe 旁 ai.config.json）。</summary>
public sealed class AiConfig
{
    public string BaseUrl { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public string Model { get; set; } = "";
    public int TimeoutSec { get; set; } = 60;
    public double Temperature { get; set; } = 0.2;

    public static string ConfigPath => Path.Combine(AppContext.BaseDirectory, "ai.config.json");

    public static AiConfig Load()
    {
        var cfg = new AiConfig();
        try
        {
            if (File.Exists(ConfigPath))
            {
                using var doc = JsonDocument.Parse(File.ReadAllBytes(ConfigPath));
                var r = doc.RootElement;
                if (r.TryGetProperty("base_url", out var p) && p.ValueKind == JsonValueKind.String) cfg.BaseUrl = p.GetString() ?? "";
                if (r.TryGetProperty("api_key", out p) && p.ValueKind == JsonValueKind.String) cfg.ApiKey = p.GetString() ?? "";
                if (r.TryGetProperty("model", out p) && p.ValueKind == JsonValueKind.String) cfg.Model = p.GetString() ?? "";
                if (r.TryGetProperty("timeout_sec", out p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out int t) && t > 0) cfg.TimeoutSec = t;
                if (r.TryGetProperty("temperature", out p) && p.ValueKind == JsonValueKind.Number && p.TryGetDouble(out double temp)) cfg.Temperature = temp;
            }
        }
        catch
        {
            // 配置坏了用默认值
        }
        if (cfg.ApiKey.Length == 0)
        {
            string? env = Environment.GetEnvironmentVariable("HSR_AI_API_KEY");
            if (!string.IsNullOrWhiteSpace(env)) cfg.ApiKey = env.Trim();
        }
        return cfg;
    }

    public void Save()
    {
        try
        {
            string json = JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["base_url"] = BaseUrl,
                ["api_key"] = ApiKey,
                ["model"] = Model,
                ["timeout_sec"] = TimeoutSec,
                ["temperature"] = Temperature,
            }, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(ConfigPath, json, new UTF8Encoding(false));
        }
        catch
        {
            // 写不了配置不影响使用
        }
    }

    public bool IsReady => !string.IsNullOrWhiteSpace(BaseUrl) && !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(Model);

    public string Endpoint
    {
        get
        {
            string b = (BaseUrl ?? "").Trim().TrimEnd('/');
            if (b.Length == 0) return "";
            if (b.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)) return b;
            return b + "/chat/completions";
        }
    }
}

public sealed record AiMessage(string Role, string Content);

public sealed class AiException : Exception
{
    public AiException(string message) : base(message) { }
}

/// <summary>OpenAI 兼容 /chat/completions 客户端（DeepSeek、OpenAI、各类中转站）。</summary>
public static class AiClient
{
    public static async Task<string> ChatAsync(AiConfig cfg, IReadOnlyList<AiMessage> messages, CancellationToken ct = default, HttpMessageHandler? handler = null)
    {
        if (string.IsNullOrWhiteSpace(cfg.BaseUrl)) throw new AiException("还没填 AI 接口地址（base_url），例如 https://api.deepseek.com/v1");
        if (string.IsNullOrWhiteSpace(cfg.ApiKey)) throw new AiException("还没填 API Key（api_key），或设置环境变量 HSR_AI_API_KEY");
        if (string.IsNullOrWhiteSpace(cfg.Model)) throw new AiException("还没填模型名（model），例如 deepseek-chat");

        using var http = handler != null ? new HttpClient(handler) : new HttpClient();
        http.Timeout = TimeSpan.FromSeconds(Math.Clamp(cfg.TimeoutSec, 5, 600));
        var body = new Dictionary<string, object?>
        {
            ["model"] = cfg.Model,
            ["messages"] = messages.Select(m => new Dictionary<string, object?> { ["role"] = m.Role, ["content"] = m.Content }).ToList(),
            ["temperature"] = cfg.Temperature,
            ["stream"] = false,
        };
        using var req = new HttpRequestMessage(HttpMethod.Post, cfg.Endpoint);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cfg.ApiKey);
        req.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

        HttpResponseMessage resp;
        try
        {
            resp = await http.SendAsync(req, ct);
        }
        catch (HttpRequestException ex)
        {
            throw new AiException($"连不上 AI 接口（{cfg.Endpoint}）：{ex.Message}");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new AiException($"AI 接口超时（{cfg.TimeoutSec} 秒）");
        }

        using (resp)
        {
            string text = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
            {
                string brief = text.Length > 300 ? text[..300] : text;
                int code = (int)resp.StatusCode;
                if (code == 401 || code == 403) throw new AiException($"AI 接口鉴权失败（HTTP {code}）：API Key 可能不对");
                if (code == 404) throw new AiException($"AI 接口 404：检查 base_url（{cfg.Endpoint}）和 model（{cfg.Model}）");
                if (code == 429) throw new AiException($"AI 接口限流（HTTP 429）：稍后再试，或换 key/模型");
                throw new AiException($"AI 接口返回 HTTP {code}：{brief}");
            }
            try
            {
                using var doc = JsonDocument.Parse(text);
                var root = doc.RootElement;
                if (root.TryGetProperty("error", out var err) && err.ValueKind == JsonValueKind.Object)
                {
                    string msg = err.TryGetProperty("message", out var m) ? m.GetString() ?? "" : err.GetRawText();
                    throw new AiException($"AI 接口报错：{msg}");
                }
                if (!root.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0)
                    throw new AiException("AI 接口响应里没有 choices");
                var msgEl = choices[0].GetProperty("message");
                if (msgEl.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String)
                    return content.GetString() ?? "";
                throw new AiException("AI 接口响应里没有 message.content");
            }
            catch (JsonException)
            {
                string brief = text.Length > 200 ? text[..200] : text;
                throw new AiException($"AI 接口返回的不是 JSON：{brief}");
            }
        }
    }

    /// <summary>连通性测试：发一条极短对话。</summary>
    public static async Task<string> TestAsync(AiConfig cfg, CancellationToken ct = default, HttpMessageHandler? handler = null)
    {
        string reply = await ChatAsync(cfg, new[] { new AiMessage("user", "回复 OK") }, ct, handler);
        string t = reply.Trim();
        if (t.Length > 40) t = t[..40] + "…";
        return $"连通正常，模型回复：{t}";
    }
}
