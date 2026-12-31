using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace PlanMi.Infrastructure.Ai;

/// <summary>
/// `Ai__Provider`: None (AI kapalı; öneri istenirse "kullanılamıyor" → hasta elle seçer), Fake (yalnızca Development/Testing),
/// Groq (Groq; `Ai__Gemini__ApiKey` da verilmişse Groq hatasında otomatik Gemini), Gemini (yalnızca Gemini).
/// Anahtarlar yalnızca ortam değişkeninde; asla repoda. Modeller sağlayıcı tarafından kapatılabilir (kapanınca HTTP 404 → logda
/// "AI model not found"): kapanış tarihleri dönemsel kontrol edilir (CLAUDE.md → Yapılacaklar).
/// </summary>
public sealed class AiOptions
{
    public const string DefaultGroqModel = "openai/gpt-oss-120b";
    public const string DefaultGeminiModel = "gemini-3.5-flash-lite";
    /// <summary>Varsayılan Groq modeli cevaptan önce düşünür; kısa JSON için düşük düşünme yeter (hız ve kota).</summary>
    public const string DefaultGroqReasoningEffort = "low";

    public string Provider { get; set; } = "None";
    public int TimeoutSeconds { get; set; } = 10;
    public ProviderOptions Groq { get; set; } = new() { BaseUrl = "https://api.groq.com/openai/v1/", Model = DefaultGroqModel, ReasoningEffort = DefaultGroqReasoningEffort };
    public ProviderOptions Gemini { get; set; } = new() { BaseUrl = "https://generativelanguage.googleapis.com/v1beta/", Model = DefaultGeminiModel };

    public sealed class ProviderOptions
    {
        public string? ApiKey { get; set; }
        public string Model { get; set; } = "";
        public string BaseUrl { get; set; } = "";
        /// <summary>Yalnızca Groq: low | medium | high; "none" → alan hiç gönderilmez (düşünmeyen modeller bu alanı reddeder).</summary>
        public string ReasoningEffort { get; set; } = "";
    }

    /// <summary>Boş bırakılan model/düşünme ayarı (`Ai__Groq__Model=`) koddaki varsayılana döner.</summary>
    public void ApplyDefaults()
    {
        if (string.IsNullOrWhiteSpace(Groq.Model)) Groq.Model = DefaultGroqModel;
        if (string.IsNullOrWhiteSpace(Groq.ReasoningEffort)) Groq.ReasoningEffort = DefaultGroqReasoningEffort;
        if (string.IsNullOrWhiteSpace(Gemini.Model)) Gemini.Model = DefaultGeminiModel;
    }

    public static readonly string[] ReasoningEfforts = ["none", "low", "medium", "high"];

    public static readonly string[] Providers = ["None", "Fake", "Groq", "Gemini"];
}

/// <summary>Başlangıç doğrulaması: seçilen sağlayıcının anahtarı yoksa uygulama anlaşılır hatayla açılmaz.</summary>
public sealed class AiOptionsValidator(IHostEnvironment env) : IValidateOptions<AiOptions>
{
    public ValidateOptionsResult Validate(string? name, AiOptions o)
    {
        var errors = new List<string>();
        var provider = AiOptions.Providers.FirstOrDefault(p => p.Equals(o.Provider, StringComparison.OrdinalIgnoreCase));
        if (provider is null)
            errors.Add($"Ai__Provider geçersiz: '{o.Provider}'. Geçerli değerler: {string.Join(", ", AiOptions.Providers)}.");
        if (provider == "Fake" && !(env.IsDevelopment() || env.IsEnvironment("Testing")))
            errors.Add("Ai__Provider=Fake yalnızca geliştirmede kullanılabilir; canlıda Groq veya Gemini seçin (ya da None).");
        if (provider == "Groq" && string.IsNullOrWhiteSpace(o.Groq.ApiKey))
            errors.Add("Ai__Provider=Groq ama Ai__Groq__ApiKey boş.");
        if (provider == "Gemini" && string.IsNullOrWhiteSpace(o.Gemini.ApiKey))
            errors.Add("Ai__Provider=Gemini ama Ai__Gemini__ApiKey boş.");
        if (provider == "Groq" && !AiOptions.ReasoningEfforts.Contains(o.Groq.ReasoningEffort, StringComparer.OrdinalIgnoreCase))
            errors.Add($"Ai__Groq__ReasoningEffort geçersiz. Geçerli değerler: {string.Join(", ", AiOptions.ReasoningEfforts)}.");
        if (o.TimeoutSeconds is < 2 or > 60) errors.Add("Ai__TimeoutSeconds 2–60 arasında olmalı.");
        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
