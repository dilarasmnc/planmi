using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace PlanMi.Infrastructure.Ai;

/// <summary>
/// `Ai__Provider`: None (AI kapalı; öneri istenirse "kullanılamıyor" → hasta elle seçer), Fake (yalnızca Development/Testing),
/// Groq (Groq; `Ai__Gemini__ApiKey` da verilmişse Groq hatasında otomatik Gemini), Gemini (yalnızca Gemini).
/// Anahtarlar yalnızca ortam değişkeninde; asla repoda.
/// </summary>
public sealed class AiOptions
{
    public string Provider { get; set; } = "None";
    public int TimeoutSeconds { get; set; } = 10;
    public ProviderOptions Groq { get; set; } = new() { BaseUrl = "https://api.groq.com/openai/v1/", Model = "llama-3.3-70b-versatile" };
    public ProviderOptions Gemini { get; set; } = new() { BaseUrl = "https://generativelanguage.googleapis.com/v1beta/", Model = "gemini-2.5-flash" };

    public sealed class ProviderOptions
    {
        public string? ApiKey { get; set; }
        public string Model { get; set; } = "";
        public string BaseUrl { get; set; } = "";
    }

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
        if (provider is "Groq" && string.IsNullOrWhiteSpace(o.Groq.Model)) errors.Add("Ai__Groq__Model boş.");
        if (provider is "Gemini" or "Groq" && !string.IsNullOrWhiteSpace(o.Gemini.ApiKey) && string.IsNullOrWhiteSpace(o.Gemini.Model))
            errors.Add("Ai__Gemini__Model boş.");
        if (o.TimeoutSeconds is < 2 or > 60) errors.Add("Ai__TimeoutSeconds 2–60 arasında olmalı.");
        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
