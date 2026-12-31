using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PlanMi.Application.Ai;
using PlanMi.Infrastructure.Ai;

namespace PlanMi.UnitTests;

/// <summary>Sağlayıcıların HTTP sözleşmesi (gerçek servise gitmeden), Groq→Gemini geçişi ve başlangıç doğrulaması.</summary>
public class AiProviderTests
{
    private sealed class Stub(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Req, string Body)> Seen { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Seen.Add((request, request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct)));
            return respond(request);
        }
    }

    private static readonly ILogger Log = NullLogger.Instance;

    private sealed class ListLogger : ILogger
    {
        public List<(LogLevel Level, string Text)> Lines { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? ex, Func<TState, Exception?, string> format) =>
            Lines.Add((level, format(state, ex)));
    }

    private static HttpResponseMessage Json(string body, HttpStatusCode code = HttpStatusCode.OK) =>
        new(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static readonly AiRequest Req = new("test", "SYSTEM", "USER", 60);
    private static AiOptions.ProviderOptions Groq => new AiOptions().Groq.With(k => k.ApiKey = "gsk_test");
    private static AiOptions.ProviderOptions Gemini => new AiOptions().Gemini.With(k => k.ApiKey = "gem_test");

    [Fact]
    public async Task Groq_sends_json_mode_chat_request_and_reads_content()
    {
        var stub = new Stub(_ => Json("""{"choices":[{"message":{"content":"{\"treatment\":\"T1\",\"emergency\":false}"}}]}"""));
        var text = await new GroqAiProvider(new HttpClient(stub), Groq, Log).CompleteJsonAsync(Req, default);
        Assert.Equal("""{"treatment":"T1","emergency":false}""", text);
        var (req, body) = Assert.Single(stub.Seen);
        Assert.Equal("https://api.groq.com/openai/v1/chat/completions", req.RequestUri!.ToString());
        Assert.Equal("Bearer gsk_test", req.Headers.Authorization!.ToString());
        using var doc = JsonDocument.Parse(body);
        Assert.Equal("json_object", doc.RootElement.GetProperty("response_format").GetProperty("type").GetString());
        Assert.Equal("openai/gpt-oss-120b", doc.RootElement.GetProperty("model").GetString());
        Assert.Equal(0, doc.RootElement.GetProperty("temperature").GetInt32());
        Assert.Equal("low", doc.RootElement.GetProperty("reasoning_effort").GetString());
        Assert.Equal(60, doc.RootElement.GetProperty("max_tokens").GetInt32());
        Assert.Equal("system", doc.RootElement.GetProperty("messages")[0].GetProperty("role").GetString());
    }

    [Fact]
    public async Task Gemini_sends_key_in_header_not_url_and_skips_thought_parts()
    {
        var stub = new Stub(_ => Json("""{"candidates":[{"content":{"parts":[{"text":"thinking...","thought":true},{"text":"{\"treatment\":null,\"emergency\":true}"}]}}]}"""));
        var text = await new GeminiAiProvider(new HttpClient(stub), Gemini, Log).CompleteJsonAsync(Req, default);
        Assert.Equal("""{"treatment":null,"emergency":true}""", text);
        var (req, body) = Assert.Single(stub.Seen);
        Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models/gemini-3.5-flash-lite:generateContent", req.RequestUri!.ToString());
        Assert.DoesNotContain("gem_test", req.RequestUri!.ToString());
        Assert.Equal("gem_test", req.Headers.GetValues("x-goog-api-key").Single());
        using var doc = JsonDocument.Parse(body);
        Assert.Equal("application/json", doc.RootElement.GetProperty("generationConfig").GetProperty("responseMimeType").GetString());
        Assert.Equal("SYSTEM", doc.RootElement.GetProperty("systemInstruction").GetProperty("parts")[0].GetProperty("text").GetString());
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Http_errors_become_unavailable(HttpStatusCode code)
    {
        var groq = new GroqAiProvider(new HttpClient(new Stub(_ => Json("{}", code))), Groq, Log);
        var ex = await Assert.ThrowsAsync<AiUnavailableException>(() => groq.CompleteJsonAsync(Req, default));
        Assert.Contains(((int)code).ToString(), ex.Message);
    }

    [Fact]
    public async Task Groq_reasoning_effort_none_is_not_sent()
    {
        var stub = new Stub(_ => Json("""{"choices":[{"message":{"content":"{}"}}]}"""));
        await new GroqAiProvider(new HttpClient(stub), Groq.With(o => o.ReasoningEffort = "none"), Log).CompleteJsonAsync(Req, default);
        Assert.DoesNotContain("reasoning_effort", stub.Seen.Single().Body);
    }

    [Theory] // kapatılmış model: ayrı uyarı; yanıt gövdesi ve anahtar loga girmez
    [InlineData("Groq", HttpStatusCode.NotFound, """{"error":{"code":"model_not_found","message":"GIZLI-GOVDE"}}""", true)]
    [InlineData("Groq", HttpStatusCode.BadRequest, """{"error":{"code":"model_decommissioned","message":"GIZLI-GOVDE"}}""", true)]
    [InlineData("Groq", HttpStatusCode.BadRequest, """{"error":{"code":"json_validate_failed","message":"GIZLI-GOVDE"}}""", false)]
    [InlineData("Groq", HttpStatusCode.BadRequest, "bozuk", false)]
    [InlineData("Groq", HttpStatusCode.TooManyRequests, "{}", false)]
    [InlineData("Gemini", HttpStatusCode.NotFound, """{"error":{"code":404,"status":"NOT_FOUND","message":"GIZLI-GOVDE"}}""", true)]
    [InlineData("Gemini", HttpStatusCode.BadRequest, """{"error":{"code":400}}""", false)]
    public async Task Missing_model_is_logged_as_a_separate_warning(string provider, HttpStatusCode code, string body, bool warns)
    {
        var log = new ListLogger();
        var http = new HttpClient(new Stub(_ => Json(body, code)));
        IAiProvider ai = provider == "Groq" ? new GroqAiProvider(http, Groq, log) : new GeminiAiProvider(http, Gemini, log);
        var ex = await Assert.ThrowsAsync<AiUnavailableException>(() => ai.CompleteJsonAsync(Req, default));
        Assert.Equal(warns, ex.Message.Contains("model not found"));
        if (!warns) { Assert.Empty(log.Lines); return; }
        var (level, text) = Assert.Single(log.Lines);
        Assert.Equal(LogLevel.Warning, level);
        Assert.StartsWith("AI model not found", text);
        Assert.Contains(provider == "Groq" ? AiOptions.DefaultGroqModel : AiOptions.DefaultGeminiModel, text);
        Assert.Contains($"Ai__{provider}__Model", text);
        Assert.DoesNotContain("GIZLI-GOVDE", text);
        Assert.DoesNotContain("_test", text);
    }

    [Fact]
    public void Blank_model_settings_use_the_built_in_defaults()
    {
        var o = new AiOptions();
        (o.Groq.Model, o.Groq.ReasoningEffort, o.Gemini.Model) = ("", " ", "");
        o.ApplyDefaults();
        Assert.Equal(("openai/gpt-oss-120b", "low", "gemini-3.5-flash-lite"), (o.Groq.Model, o.Groq.ReasoningEffort, o.Gemini.Model));
        o.Groq.Model = "baska/model";
        o.ApplyDefaults();
        Assert.Equal("baska/model", o.Groq.Model);
    }

    [Fact]
    public void Invalid_reasoning_effort_stops_startup()
    {
        var o = new AiOptions { Provider = "Groq" };
        (o.Groq.ApiKey, o.Groq.ReasoningEffort) = ("k", "cok");
        Assert.Contains("Ai__Groq__ReasoningEffort", new AiOptionsValidator(new Env("Production")).Validate(null, o).FailureMessage);
    }

    /// <summary>Düşünme payı: 60 jetonla Groq'un düşünen modeli yanıtı tamamlayamıyordu (HTTP 400).</summary>
    [Fact]
    public void Token_limits_leave_room_for_reasoning()
    {
        Assert.True(TreatmentSuggester.MaxOutputTokens >= 1000);
        foreach (var t in Enum.GetValues<PlanMi.Domain.Enums.ContentTarget>()) Assert.True(ContentAssistant.MaxOutputTokens(t) >= 1200);
    }

    [Fact]
    public async Task Unexpected_response_shape_becomes_unavailable() =>
        await Assert.ThrowsAsync<AiUnavailableException>(() =>
            new GroqAiProvider(new HttpClient(new Stub(_ => Json("""{"error":"x"}"""))), Groq, Log).CompleteJsonAsync(Req, default));

    [Fact]
    public async Task Groq_failure_falls_back_to_gemini()
    {
        var groqStub = new Stub(_ => Json("{}", HttpStatusCode.TooManyRequests));
        var geminiStub = new Stub(_ => Json("""{"candidates":[{"content":{"parts":[{"text":"{\"treatment\":\"T2\",\"emergency\":false}"}]}}]}"""));
        var ai = new FallbackAiProvider(new GroqAiProvider(new HttpClient(groqStub), Groq, Log), new GeminiAiProvider(new HttpClient(geminiStub), Gemini, Log),
            NullLogger<FallbackAiProvider>.Instance);
        Assert.Equal("""{"treatment":"T2","emergency":false}""", await ai.CompleteJsonAsync(Req, default));
        Assert.Single(groqStub.Seen);
        Assert.Single(geminiStub.Seen);
    }

    private sealed class Env(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "PlanMi";
        public string ContentRootPath { get; set; } = "/";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    [Theory]
    [InlineData("None", null, null, "Production", true)]
    [InlineData("Groq", "k", null, "Production", true)]
    [InlineData("Groq", "k", "g", "Production", true)]
    [InlineData("Gemini", null, "g", "Production", true)]
    [InlineData("Fake", null, null, "Development", true)]
    [InlineData("Fake", null, null, "Production", false)]      // sahte sağlayıcı canlıda yasak
    [InlineData("Groq", null, null, "Production", false)]      // anahtar yok
    [InlineData("Gemini", "k", null, "Production", false)]
    [InlineData("OpenAI", null, null, "Production", false)]    // bilinmeyen sağlayıcı
    public void Startup_validation(string provider, string? groqKey, string? geminiKey, string env, bool ok)
    {
        var o = new AiOptions { Provider = provider };
        o.Groq.ApiKey = groqKey;
        o.Gemini.ApiKey = geminiKey;
        Assert.Equal(ok, new AiOptionsValidator(new Env(env)).Validate(null, o).Succeeded);
    }
}

internal static class OptionsExt
{
    public static T With<T>(this T o, Action<T> set) { set(o); return o; }
}
