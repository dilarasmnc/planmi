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
///
/// HEKİM GÖZDEN GEÇİRMESİ BEKLEYENLER (şimdilik temkinli olarak acil): uyuşukluk ("numbness") ve kopan küçük parça ("chipped").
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
                @"(davul|balon) (gibi|kadar)", @"gozum(u|un)? (kapan|acilm)",      // "yüzüm davul gibi oldu", "gözüm kapanıyor"
                @"yana(k|g)[a-z]* (cok )?(sicak|yaniyor)",
                @"puffy", @"puffed up", @"like a balloon", @"(cheek|face|jaw|gum)s? (is |are |feels? )?(very |so |really )?hot\b",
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
                @"travma", @"darbe", 
                @"(?!(?<=eski |eski bir )kazadan kalan)kaza(?!n)",   // kaza ("kazandım" ve "eski kazadan kalan dişim" değil)
                @"dustum", @"carpti",
                // başkasının düşmesi; "çocuğumun dolgusu düştü" gibi cümleler hariç
                @"(cocugum|cocuk|oglum|kizim|bebegim|torunum|kardesim|annem|babam|esim)\b( (?!dis|sut|dolgu|kaplama|kron|kopru|protez|tel|braket)[a-z0-9]+){0,4} dustu",
                @"(merdiven|bisiklet|motor|salincak|sandalye|koltuk|yatak|ranza|agac|kaydirak|scooter|kaykay|yuksek)[a-z]* (asagi )?dus(tu|up|mus)",
                @"dusme(den)? sonra", @"yere dusup", @"(iceri|icine|ic) gomul", @"gomul(du|mus)", @"dis[a-z]* ice(ri|riye) (gir|gitt|itil|kact|coktu)",
                @"dis[a-z]* yerinden (oyna|kay)", @"carpma", @"yumruk",
                @"trauma", @"injur", @"accident", @"knocked", @"hit\b", @"i fell",
                @"(he|she|they|we|son|daughter|child|kid|baby|toddler|boy|girl|wife|husband|mother|father) (just )?(fell|has fallen|had a fall)",
                @"(after|since) (a |an |the |my |his |her )?(bad )?(fall|falling|hit|blow|knock|crash)\b", @"(had|took) a (bad )?fall",
                @"fell (down the stairs|from|on (my|his|her|the))", @"(tooth|teeth) (was |were |is |are |got )?(pushed|driven) (in|into|up|back)\b",
            ]),

        new("broken",
            Terms:
            [
                @"kirildi",
                @"kirik(?! bir dolgu)",             // "kırık bir dolgum var" değil ("dişim kırık", "çenemde kırık" acil)
                 @"kirdim", @"catladi", @"koptu", @"yerinden cikti", @"disim dustu",
                @"broke", @"broken", @"cracked",
                @"chip(ped)?\b",                      // HEKİM GÖZDEN GEÇİRMESİ BEKLİYOR
                 @"knocked out", @"tooth fell out",
            ]),

        new("severePain",
            Terms:
            [
                @"dayanilmaz", @"katlanilmaz", @"siddetli( bir)? (agri|sanci|zonk)", @"cok fazla agri", @"agridan uyuyam",
                @"unbearable", @"excruciating", @"severe pain", @"severe toothache", @"can ?not sleep", @"cant sleep",
                @"agridan (duram|oturam|yatam|kivran|agli|cildir|oluyorum|gozum)",
                // ağrı kesici işe yaramıyor
                @"(agri kesici|ilac)[a-z]*( [a-z0-9]+){0,3} (etmiyor|etmedi|yaramiyor|yaramadi|kesmiyor|kesmedi|gecirmiyor|gecirmedi|gecmiyor|gecmedi|yetmiyor|dindirmiyor|etkisiz|faydasiz)",
                @"agri kesici[a-z]* ragmen",
                @"(pain ?killers?|pain ?relievers?|pain (meds?|medication|relief)|ibuprofen|paracetamol)( [a-z]+){0,2} (dont|do not|doesnt|does not|didnt|did not|arent|are not|isnt|is not|not|no longer|stopped|wont)( [a-z]+){0,2} (help|work|touch|enough)",
                @"(despite|even with) (taking )?(pain ?killers?|ibuprofen|paracetamol)",
                @"agony", @"agoni[sz]ing",
            ]),

        new("airway",
            Terms:
            [
                @"nefes alam", @"nefes darlig", @"yutkunam", @"yutam", @"agzimi acam", @"cenem kilit",
                // "nefes almakta zorlanıyorum", "yutkunurken çok zorlanıyorum", "nefes almam zor"
                @"nefes al[a-z]*( [a-z]+){0,2} (zorlan(?!mi|ma)|zorluk(?! cekm)|zor\b|guclu[kg](?! cekm)|guc\b|sikinti|sorun)",
                @"yut(kun|ma|ar|ark|mak)[a-z]*( [a-z]+){0,2} (zorlan(?!mi|ma)|zorluk(?! cekm)|zor\b|guclu[kg](?! cekm)|guc\b|sikinti|sorun|agri|aci)",
                @"(zor|guc) (nefes|yutkun)", @"nefesim (daral|kesil|tikan|yetm)", @"nefessiz", @"bogul(uyor|acak)",
                @"bogazim (sis|tikan|kapan|daral)", @"agzim acilm", @"agzim(i)? zor ac",
                @"(difficult|difficulty|trouble|hard|struggl(e|ing)|painful|hurts)( [a-z]+){0,2} (breathing|breathe|swallow)",
                @"choking", @"throat (is |feels )?(closing|tight|swelling)", @"jaw (is |has )?locked", @"lockjaw", @"mouth (wont|will not|doesnt) open",
                @"(difficulty|trouble|hard) breathing", @"cant breathe", @"can ?not breathe", @"short(ness)? of breath",
                @"(difficulty|trouble|cant|can ?not) swallow", @"cant open my mouth", @"can ?not open my mouth",
            ]),

        new("abscess",
            Terms:
            [
                @"apse", @"abscess", @"irin", @"pus\b", @"cerahat",
                @"iltiha[pb][a-z]* (ak|gel|bosal|cik)",   // akan iltihap ("diş eti iltihabı" tek başına değil)
                @"oozing", @"discharge",
            ]),

        // HEKİM GÖZDEN GEÇİRMESİ BEKLİYOR: işlem sonrası uyuşukluk çoğu zaman kendiliğinden geçer; şimdilik temkinli olarak acil.
        // "uyuşturma / iğne" (anestezi) soruları bu kurala girmez.
        new("numbness",
            Terms:
            [
                @"uyusuk", @"uyusma", @"uyusuyor", @"hissizlik", @"his kaybi",
                @"(dudag|dil|cene|yanag|yuzum)[a-z]* hissetm", @"numb(ness)?\b", @"(cant|can ?not|dont|do not) feel my",
            ]),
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
