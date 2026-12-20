namespace PlanMi.Application.Ai;

/// <summary>
/// Acil belirti anahtar kelimeleri — TEK YER. Diş hekimi gözden geçirmesi için okunur tutulur; mantık EmergencyDetector'da.
///
/// Yazım kuralları (metin karşılaştırmadan önce "katlanır"):
///   • Küçük harf, Türkçe karakterler ASCII'ye çevrilir: ş→s, ı→i, ğ→g, ç→c, ö→o, ü→u ("Şişlik" → "sislik").
///   • Kesme işareti silinir ("can't" → "cant", "diş'im" → "disim"), diğer noktalama boşluk olur.
///   • Her ifade kelime BAŞINDAN eşleşir, sonu açıktır: "kirildi" → "kırıldı", "kırıldığı" da eşleşir (Türkçe ekler).
///   • Ifadeler düzenli ifade (regex) parçasıdır: "(a|b)" seçenek, "?" isteğe bağlı harf, "\b" kelime sonu,
///     "(?!x)" "ardından x gelmesin" demektir.
///
/// Değerlendirme:
///   1. Bir ifadenin hemen ardında (TR) veya önünde (EN) basit olumsuzluk varsa o eşleşme sayılmaz:
///      "ateşim yok", "şişlik ya da ateş yok", "no fever", "not swollen", "no fever or swelling".
///   2. Kuralda <see cref="EmergencyRule.Requires"/> doluysa, belirti ancak AYNI CÜMLEDE bu niteleyicilerden biri de
///      varsa acil sayılır (ör. kanama: "durmuyor", "çok", "çekimden sonra").
///   3. Cümlede <see cref="EmergencyRule.NotIn"/> bağlamı varsa (ör. "fırçalarken"), yalnızca <see cref="EmergencyRule.EvenIn"/>
///      niteleyicilerinden biri ("durmuyor", "geçmiyor") acil yapar; "çok kanıyor" tek başına yetmez.
///   4. Diğer belirsiz durumlarda temkinli kalınır: niteleyici şartı olmayan kurallarda belirti yeterlidir.
/// </summary>
public static class EmergencyKeywords
{
    public static readonly EmergencyRule[] Rules =
    [
        new("swelling",
            Terms:
            [
                @"sis(lik|ti|mis|iyor|kin)",      // şişlik, şişti, şişmiş, şişiyor, şişkin
                @"sisme(?!di|z|yecek)",            // şişme (ama "şişmedi", "şişmez" değil)
                @"swell", @"swollen",
            ]),

        new("bleeding",
            Terms:
            [
                @"kanama(?!di|mis|z)",             // kanama (ama "kanamadı", "kanamaz" değil)
                @"kaniyor", @"kaniyo", @"kanadi", @"kanamaya",
                @"kan (geliyor|akiyor|gel|ak)",
                @"bleed", @"blood",
            ],
            // Kanama tek başına acil değildir (diş eti kanaması çok yaygın). Aynı cümlede şunlardan biri gerekir:
            Requires:
            [
                // durmuyor / geçmiyor / sürekli
                @"durm(uyor|ayan|adan|adi|az)", @"dinm(iyor|eyen|edi)", @"gecm(iyor|eyen|edi)", @"kesilm(iyor|eyen|edi)",
                @"surekli", @"saatlerdir", @"hala\b",
                @"(wont|will not|doesnt|does not|didnt|did not|cant|cannot|can not) stop", @"not stopping",
                @"(hasnt|has not|havent|have not) stopped", @"keeps? bleeding", @"constant", @"continuous", @"non ?stop",
                @"for hours", @"still bleeding",
                // çekimden / ameliyattan sonra
                @"cekim", @"cekil", @"ameliyat", @"operasyon",
                @"extraction", @"extracted", @"(tooth|teeth) (was |were )?(pulled|removed|taken out)", @"surgery",
                // çok / fazla
                @"cok(ca)?\b", @"fazla", @"asiri", @"bol\b", @"siddetli",
                @"a lot", @"lots of", @"heav(y|ily)", @"profuse", @"so much", @"very", @"excessive",
            ],
            // Fırçalarken / diş ipi kullanırken diş eti kanaması acil değildir ...
            NotIn:
            [
                @"fircala", @"fircalar", @"dis ipi", @"arayuz fircasi",
                @"brush", @"floss",
            ],
            // ... meğer ki kanama durmuyor / geçmiyor olsun ("fırçalarken çok kanıyor" yetmez).
            EvenIn:
            [
                @"durm(uyor|ayan|adan|adi|az)", @"dinm(iyor|eyen|edi)", @"gecm(iyor|eyen|edi)", @"kesilm(iyor|eyen|edi)",
                @"(wont|will not|doesnt|does not|didnt|did not|cant|cannot|can not) stop", @"not stopping",
                @"(hasnt|has not|havent|have not) stopped", @"for hours", @"non ?stop",
            ]),

        new("fever",
            Terms: [@"ates", @"fever", @"high temperature"]),

        new("trauma",
            Terms:
            [
                @"travma", @"darbe", @"kaza(?!n)",   // kaza (ama "kazandım" değil)
                @"dustum", @"carpti", @"carpma", @"yumruk",
                @"trauma", @"injur", @"accident", @"knocked", @"hit\b", @"i fell",
            ]),

        new("broken",
            Terms:
            [
                @"kirildi", @"kirik", @"kirdim", @"catladi", @"koptu", @"yerinden cikti", @"disim dustu",
                @"broke", @"broken", @"cracked", @"knocked out", @"tooth fell out",
            ]),

        new("severePain",
            Terms:
            [
                @"dayanilmaz", @"katlanilmaz", @"siddetli( bir)? (agri|sanci|zonk)", @"cok fazla agri", @"agridan uyuyam",
                @"unbearable", @"excruciating", @"severe pain", @"severe toothache", @"can ?not sleep", @"cant sleep",
            ]),

        new("airway",
            Terms:
            [
                @"nefes alam", @"nefes darlig", @"yutkunam", @"yutam", @"agzimi acam", @"cenem kilit",
                @"(difficulty|trouble|hard) breathing", @"cant breathe", @"can ?not breathe", @"short(ness)? of breath",
                @"(difficulty|trouble|cant|can ?not) swallow", @"cant open my mouth", @"can ?not open my mouth",
            ]),

        new("abscess",
            Terms: [@"apse", @"abscess", @"irin", @"pus\b"]),
    ];

    /// <summary>TR: belirtinin HEMEN ARDINDAN gelen olumsuzluk ("ateşim yok", "ateşim de yok", "kırık değil").</summary>
    public static readonly string[] NegationAfter = ["yok", "degil", "olmadi", "olmuyor", "gorulmedi"];

    /// <summary>EN: belirtinin HEMEN ÖNÜNDEKİ olumsuzluk ("no fever", "not swollen", "don't have a fever").</summary>
    public static readonly string[] NegationBefore =
    [
        "no", "not", "without", "never", "isnt", "arent", "wasnt", "werent", "no signs? of",
        "(dont|do not|didnt|did not) have", "(havent|have not|hasnt|has not) had", "(dont|do not|didnt|did not) see",
    ];
}

/// <param name="Category">Kısa ad (log/test; metnin kendisi hiçbir yerde loglanmaz).</param>
/// <param name="Terms">Belirti ifadeleri.</param>
/// <param name="Requires">Doluysa belirti ancak aynı cümlede bunlardan biriyle acil sayılır.</param>
/// <param name="NotIn">Cümlede bu bağlam varsa acil sayılmaz ...</param>
/// <param name="EvenIn">... meğer ki bunlardan biri de olsun.</param>
public sealed record EmergencyRule(
    string Category,
    string[] Terms,
    string[]? Requires = null,
    string[]? NotIn = null,
    string[]? EvenIn = null);
