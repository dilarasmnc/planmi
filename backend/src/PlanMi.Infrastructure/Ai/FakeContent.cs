using System.Text.Json;
using System.Text.RegularExpressions;

namespace PlanMi.Infrastructure.Ai;

/// <summary>
/// Sahte içerik asistanı: yalnızca istemdeki &lt;facts&gt; satırlarından ve &lt;notes&gt; bloğundan şablon metin üretir
/// (gerçek bir model gibi yalnızca gönderileni görür). Yöneticinin notu metne eklenir; böylece yasak ifade uyarıları
/// geliştirmede ve E2E'de AI çıktısı üzerinde de denenebilir.
/// </summary>
internal static partial class FakeContent
{
    [GeneratedRegex(@"^([a-zA-Z.]+): (.*)$", RegexOptions.Multiline)]
    private static partial Regex FactLine();

    [GeneratedRegex(@"<notes>\n(.*)\n</notes>", RegexOptions.Singleline)]
    private static partial Regex NotesBlock();

    public static string Write(string userContent)
    {
        var facts = FactLine().Matches(userContent).ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value.Trim());
        string F(string key) => facts.GetValueOrDefault(key) ?? "";
        var notes = NotesBlock().Match(userContent).Groups[1].Value.Trim();
        var en = F("language") == "en";
        var clinic = F("clinic");
        var location = F("location");
        var treatments = F("treatments").Split("; ", StringSplitOptions.RemoveEmptyEntries);
        var some = string.Join(", ", treatments.Take(4));
        var extra = notes.Length == 0 ? "" : en ? $" Highlights: {notes}." : $" Öne çıkanlar: {notes}.";

        object result = F("target") switch
        {
            "Tagline" => new { text = en ? $"Dental care in {Or(location, "your area")}" : $"Diş sağlığınız için {clinic}" },
            "About" => new
            {
                text = en
                    ? $"{clinic} is a dental clinic{(location.Length > 0 ? $" in {location}" : "")}. Treatments offered include {some}.{extra}\n\n" +
                      "You can book an appointment online or contact the clinic for information."
                    : $"{clinic}{(location.Length > 0 ? $", {location} bölgesinde" : "")} hizmet veren bir diş kliniğidir. Kliniğimizde {some} gibi tedaviler sunulmaktadır.{extra}\n\n" +
                      "Online randevu alabilir ya da bilgi için kliniğimize ulaşabilirsiniz.",
            },
            "SeoTitle" => new { text = en ? $"{clinic} | Dental Clinic {location}".Trim() : $"{clinic} | Diş Kliniği {location}".Trim() },
            "SeoDescription" => new
            {
                text = en
                    ? $"{clinic}: {some} and other dental treatments. Book your appointment online."
                    : $"{clinic}: {some} ve diğer diş tedavileri. Online randevu alabilirsiniz.",
            },
            "TreatmentDescription" => new
            {
                text = en
                    ? $"{F("subject")} is planned after an examination by our dentist. A typical appointment takes about {F("subject.durationMinutes")} minutes.{extra}\n\nPlease book an examination for detailed information."
                    : $"{F("subject")} tedavisi, hekimimizin muayenesinin ardından planlanır. Bir randevu ortalama {F("subject.durationMinutes")} dakika sürer.{extra}\n\nAyrıntılı bilgi için muayene randevusu alabilirsiniz.",
            },
            "DentistBio" => new
            {
                text = string.Join(" ", new[]
                {
                    en ? $"{F("subject")} works at {clinic}." : $"{F("subject")}, {clinic} bünyesinde çalışmaktadır.",
                    F("subject.specialty") is { Length: > 0 } sp ? (en ? $"Field: {sp}." : $"Uzmanlık alanı: {sp}.") : "",
                    F("subject.education") is { Length: > 0 } ed ? (en ? $"Education: {ed}." : $"Eğitim: {ed}.") : "",
                    F("subject.experienceYears") is { Length: > 0 } y ? (en ? $"{y} years of experience." : $"{y} yıllık mesleki deneyime sahiptir.") : "",
                    extra.Trim(),
                }.Where(x => x.Length > 0)),
            },
            "Faq" => notes.Length == 0
                ? new
                {
                    question = en ? "How can I book an appointment?" : "Nasıl randevu alabilirim?",
                    answer = en
                        ? "You can book online with the \"Book an appointment\" button on this page or call the clinic."
                        : "Bu sayfadaki \"Randevu Al\" düğmesiyle online randevu alabilir ya da kliniği arayabilirsiniz.",
                }
                : new
                {
                    question = notes.TrimEnd('?', '.', ' ') + "?",
                    answer = en
                        ? "Your dentist gives the most accurate information on this after an examination. You can book an examination online."
                        : "Bu konuda en doğru bilgiyi muayene sonrasında hekiminiz verir. Muayene için online randevu alabilirsiniz.",
                },
            _ => new { text = "" },
        };
        return JsonSerializer.Serialize(result);
    }

    private static string Or(string value, string fallback) => value.Length > 0 ? value : fallback;
}
