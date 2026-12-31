namespace PlanMi.Application.Ai;

/// <summary>
/// Sağlık tanıtım kurallarına aykırı olabilecek ifadeler — TEK YER (Sağlık Hizmetlerinde Tanıtım ve Bilgilendirme
/// Faaliyetleri Hk. Yönetmelik). Hem AI taslaklarına hem yöneticinin elle yazdığı metne uygulanır; yalnızca UYARIR,
/// yöneticinin kendi metnini engellemez (onaylı). Liste ileride hukukçu/hekim tarafından gözden geçirilebilir.
///
/// Yazım kuralları (karşılaştırmadan önce metin "katlanır"; konumlar korunur ki asıl metindeki ifade gösterilebilsin):
///   • Küçük harf, Türkçe karakterler ASCII: ş→s, ı→i, ğ→g, ç→c, ö→o, ü→u ("Ağrısız" → "agrisiz").
///   • Harf, rakam ve % dışındaki her karakter boşluk sayılır; ifadedeki boşluk bir veya daha fazla ayırıcıyla eşleşir
///     ("en iyi" → "en iyi", "en-iyi", "en   iyi"; "pain free" → "pain-free").
///   • İfade kelime BAŞINDAN eşleşir, sonu açıktır ("garanti" → "garantili", "garantisi"); kelimenin tamamı isteniyorsa "\b".
/// </summary>
public static class ProhibitedPhrases
{
    public static readonly ProhibitedCategory[] Categories =
    [
        // Sonuç vaadi / kesinlik
        new("guarantee",
        [
            @"garanti", @"kesin sonuc", @"kesin cozum", @"%100", @"% 100", @"100%", @"100 %", @"yuzde yuz\b",
            @"risksiz", @"mucize", @"omur boyu",
            @"guarantee", @"risk free", @"miracle", @"lifetime result",
            // kalıcılık iddiası (diş hekimliği terimi olan "kalıcı diş" / "permanent teeth" değil)
            @"kalici(?! dis)", @"permanent(?! (teeth|tooth|molar|dentition))", @"lifelong",
        ]),

        // Üstünlük / karşılaştırma iddiası
        new("superlative",
        [
            @"en iyi", @"en kaliteli", @"en uygun (fiyat|ucret)", @"en ucuz", @"en ileri", @"en guvenilir", @"en basarili",
            @"bir numara", @"1 numara", @"lider\b", @"liderlerinden", @"essiz", @"rakipsiz", @"benzersiz",
            @"best\b", @"number one", @"no 1\b", @"leading (clinic|dental|provider)", @"market leader", @"industry leading", @"unrivaled", @"unrivalled", @"unmatched", @"cheapest", @"top rated",
        ]),

        // Fiyat, indirim, kampanya, hediye
        new("price",
        [
            @"fiyat", @"ucret", @"indirim", @"kampanya", @"taksit", @"ucuz", @"bedava", @"hediye", @"firsat", @"promosyon",
            @"price", @"pricing", @"discount", @"campaign", @"cheap", @"free of charge", @"for free\b", @"free (consultation|check|exam|whitening|cleaning)",
            @"installment", @"promo",
            @"special offer", @"deal\b",
        ]),

        // Ağrısız / acısız tedavi vaadi
        new("painless",
        [
            @"agrisiz", @"acisiz", @"sizisiz",
            @"painless", @"pain free",
            // "ağrı yapmaz", "acı hissetmezsiniz", "should not hurt", "does not cause pain"
            @"(agri|aci) (yapmaz|yapmayan|vermez|vermeyen|olmaz\b|olmayacak|hissetmez|hissetmeyecek|hissedilmez|duymaz|duyulmaz|duymayacak)",
            @"acitmaz", @"acitmayan", @"acimaz\b", @"acimayacak",
            @"(should|does|do|will|would) not (hurt|cause (any )?(pain|discomfort)|be painful)",
            @"(shouldn|doesn|don|won|wouldn) t (hurt|cause (any )?(pain|discomfort)|be painful)",
            @"(not|won t|don t) feel (any )?pain", @"without (any )?pain", @"feel no pain",
        ]),

        // Teşekkür, memnuniyet, hasta yorumu / tavsiyesi
        new("testimonial",
        [
            @"tesekkur", @"memnun", @"mutlu hasta", @"hasta yorum", @"hastalarimizin yorum", @"tavsiye ed", @"referans",
            @"thank", @"satisfied", @"satisfaction", @"happy patients", @"testimonial", @"patient reviews", @"recommend us",
        ]),

        // Tedavi öncesi / sonrası karşılaştırması
        new("beforeAfter",
        [
            @"oncesi ve sonrasi", @"oncesi sonrasi", @"once sonra",
            @"before and after", @"before after",
        ]),
    ];
}

/// <param name="Key">Arayüzde açıklaması çevrilen kategori anahtarı (`content.cat.{Key}`).</param>
/// <param name="Phrases">Katlanmış metinde aranan ifadeler.</param>
public sealed record ProhibitedCategory(string Key, string[] Phrases);
