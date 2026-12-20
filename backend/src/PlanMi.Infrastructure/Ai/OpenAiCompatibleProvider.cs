using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using PlanMi.Application.Ai;

namespace PlanMi.Infrastructure.Ai;

/// <summary>
/// Groq (OpenAI uyumlu Chat Completions: POST {BaseUrl}chat/completions). JSON modu (`response_format: json_object`),
/// sıcaklık 0. HTTP hatası, kota (429), zaman aşımı ve beklenmeyen yanıt → <see cref="AiUnavailableException"/>.
/// </summary>
public sealed class GroqAiProvider(HttpClient http, AiOptions.ProviderOptions o) : IAiProvider
{
    public string Name => "Groq";

    public async Task<string> CompleteJsonAsync(AiRequest r, CancellationToken ct)
    {
        using var msg = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(o.BaseUrl), "chat/completions"))
        {
            Content = JsonContent.Create(new
            {
                model = o.Model,
                temperature = 0,
                max_tokens = r.MaxOutputTokens,
                response_format = new { type = "json_object" },
                messages = new object[]
                {
                    new { role = "system", content = r.SystemPrompt },
                    new { role = "user", content = r.UserContent },
                },
            }),
        };
        msg.Headers.Authorization = new AuthenticationHeaderValue("Bearer", o.ApiKey);
        using var res = await AiHttp.SendAsync(http, msg, Name, ct);
        try
        {
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStreamAsync(ct));
            return doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString()
                   ?? throw new AiUnavailableException("Groq: empty content");
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException)
        {
            throw new AiUnavailableException("Groq: unexpected response shape", ex);
        }
    }
}

/// <summary>
/// Gemini (POST {BaseUrl}models/{model}:generateContent, anahtar `x-goog-api-key` başlığında — URL'de/loglarda görünmez).
/// `responseMimeType: application/json`, sıcaklık 0, sistem talimatı ayrı alanda.
/// </summary>
public sealed class GeminiAiProvider(HttpClient http, AiOptions.ProviderOptions o) : IAiProvider
{
    public string Name => "Gemini";

    public async Task<string> CompleteJsonAsync(AiRequest r, CancellationToken ct)
    {
        using var msg = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(o.BaseUrl), $"models/{Uri.EscapeDataString(o.Model)}:generateContent"))
        {
            Content = JsonContent.Create(new
            {
                systemInstruction = new { parts = new[] { new { text = r.SystemPrompt } } },
                contents = new[] { new { role = "user", parts = new[] { new { text = r.UserContent } } } },
                // Düşünen modellerde düşünme jetonları da bu sınıra sayılır; kısa JSON için geniş tutulur.
                generationConfig = new { temperature = 0, responseMimeType = "application/json", maxOutputTokens = Math.Max(r.MaxOutputTokens, 1024) },
            }),
        };
        msg.Headers.Add("x-goog-api-key", o.ApiKey);
        using var res = await AiHttp.SendAsync(http, msg, Name, ct);
        try
        {
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStreamAsync(ct));
            var parts = doc.RootElement.GetProperty("candidates")[0].GetProperty("content").GetProperty("parts");
            var text = string.Concat(parts.EnumerateArray()
                .Where(p => !(p.TryGetProperty("thought", out var th) && th.ValueKind == JsonValueKind.True))
                .Select(p => p.TryGetProperty("text", out var t) ? t.GetString() : ""));
            return string.IsNullOrWhiteSpace(text) ? throw new AiUnavailableException("Gemini: empty content") : text;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException)
        {
            throw new AiUnavailableException("Gemini: unexpected response shape", ex);
        }
    }
}

internal static class AiHttp
{
    public static async Task<HttpResponseMessage> SendAsync(HttpClient http, HttpRequestMessage msg, string provider, CancellationToken ct)
    {
        HttpResponseMessage res;
        try
        {
            res = await http.SendAsync(msg, HttpCompletionOption.ResponseHeadersRead, ct);
        }
        catch (HttpRequestException ex)
        {
            throw new AiUnavailableException($"{provider}: network error", ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new AiUnavailableException($"{provider}: timeout", ex);
        }
        if (!res.IsSuccessStatusCode)
        {
            var code = (int)res.StatusCode;
            res.Dispose();
            // Yanıt gövdesi loglanmaz (isteğin bir kısmını yansıtabilir).
            throw new AiUnavailableException($"{provider}: HTTP {code}");
        }
        return res;
    }
}

/// <summary>Birincil sağlayıcı (Groq) hata/kota/zaman aşımında ikincile (Gemini) düşer.</summary>
public sealed class FallbackAiProvider(IAiProvider primary, IAiProvider secondary, ILogger<FallbackAiProvider> log) : IAiProvider
{
    public string Name => $"{primary.Name}→{secondary.Name}";

    public async Task<string> CompleteJsonAsync(AiRequest r, CancellationToken ct)
    {
        try
        {
            return await primary.CompleteJsonAsync(r, ct);
        }
        catch (AiUnavailableException ex)
        {
            log.LogWarning("AI primary {Provider} failed ({Reason}); falling back to {Secondary}",
                primary.Name, ex.Message, secondary.Name);
            return await secondary.CompleteJsonAsync(r, ct);
        }
    }
}

/// <summary>`Ai__Provider=None`: hiçbir dış servise istek yok; öneri "kullanılamıyor" olur, hasta elle seçer.</summary>
public sealed class DisabledAiProvider : IAiProvider
{
    public string Name => "None";
    public bool IsEnabled => false;
    public Task<string> CompleteJsonAsync(AiRequest r, CancellationToken ct) => throw new AiUnavailableException("AI disabled");
}
