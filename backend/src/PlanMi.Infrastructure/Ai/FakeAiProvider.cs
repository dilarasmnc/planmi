using System.Text.Json;
using System.Text.RegularExpressions;
using PlanMi.Application.Ai;

namespace PlanMi.Infrastructure.Ai;

/// <summary>
/// Geliştirme/test sağlayıcısı (`Ai__Provider=Fake`): dış servise gitmez. Gerçek bir dil modeli gibi yalnızca kendisine
/// gönderilen istemi görür: tedavi listesinden ve &lt;complaint&gt; bloğundan anahtar kelimeyle seçim yapıp JSON döndürür.
/// Canlıda kullanılamaz (<see cref="AiOptionsValidator"/>).
/// </summary>
public sealed partial class FakeAiProvider : IAiProvider
{
    public string Name => "Fake";

    private static readonly (string[] Complaint, string[] Treatment)[] Map =
    [
        (["kanal", "zonkl", "root canal", "throbb"], ["kanal", "root canal"]),
        (["dolgu", "çürük", "curuk", "oyuk", "delik", "filling", "cavity", "hole"], ["dolgu", "filling"]),
        (["diş taşı", "dis tasi", "taş", "temizl", "tartar", "scaling", "cleaning"], ["taşı", "scaling", "temizl"]),
        (["çek", "yirmilik", "extract", "wisdom", "pull"], ["çekim", "extraction"]),
        (["implant", "eksik diş", "missing tooth"], ["implant"]),
        (["tel ", "ortodont", "çapraşık", "carpasik", "braces", "crooked"], ["ortodont", "orthodont"]),
        (["kontrol", "muayene", "check", "examination"], ["muayene", "examination"]),
    ];

    [GeneratedRegex(@"^(T\d+): (.*)$", RegexOptions.Multiline)]
    private static partial Regex ListLine();

    [GeneratedRegex(@"<complaint>\n(.*)\n</complaint>", RegexOptions.Singleline)]
    private static partial Regex ComplaintBlock();

    public Task<string> CompleteJsonAsync(AiRequest r, CancellationToken ct)
    {
        if (r.Purpose == ContentAssistant.Purpose) return Task.FromResult(FakeContent.Write(r.UserContent));
        var list = ListLine().Matches(r.UserContent).Select(m => (Key: m.Groups[1].Value, Name: m.Groups[2].Value.ToLowerInvariant())).ToList();
        var complaint = ComplaintBlock().Match(r.UserContent).Groups[1].Value.ToLowerInvariant();
        string? key = null;
        foreach (var (words, names) in Map)
        {
            if (!words.Any(complaint.Contains)) continue;
            key = list.FirstOrDefault(x => names.Any(x.Name.Contains)).Key;
            if (key is not null) break;
        }
        key ??= list.FirstOrDefault(x => x.Name.Contains("muayene") || x.Name.Contains("examination")).Key;
        return Task.FromResult(JsonSerializer.Serialize(new { treatment = key, emergency = EmergencyDetector.IsEmergency(complaint) }));
    }
}
