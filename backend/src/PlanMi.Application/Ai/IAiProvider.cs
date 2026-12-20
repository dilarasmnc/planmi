namespace PlanMi.Application.Ai;

/// <summary>Tek bir yapılandırılmış (JSON) AI isteği. İçerik çağıran tarafından kişisel veriden temizlenmiş olmalıdır.</summary>
/// <param name="Purpose">Log/ölçüm için kısa amaç adı (ör. "treatmentSuggestion"); içerik loglanmaz.</param>
public sealed record AiRequest(string Purpose, string SystemPrompt, string UserContent, int MaxOutputTokens = 200);

/// <summary>
/// AI sağlayıcı soyutlaması (Groq, Gemini, geliştirmede sahte sağlayıcı). Yalnızca JSON metni döndürür; çıktı her zaman
/// çağıran tarafta doğrulanır, sağlayıcıya güvenilmez. Hata, kota, zaman aşımı → <see cref="AiUnavailableException"/>.
/// </summary>
public interface IAiProvider
{
    string Name { get; }
    /// <summary>`Ai__Provider=None` ise false (arayüz AI düğmelerini kapalı gösterir).</summary>
    bool IsEnabled => true;
    Task<string> CompleteJsonAsync(AiRequest request, CancellationToken ct);
}

public sealed class AiUnavailableException(string message, Exception? inner = null) : Exception(message, inner);
