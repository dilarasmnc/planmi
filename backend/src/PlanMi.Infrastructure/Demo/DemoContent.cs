using PlanMi.Domain.Common;

namespace PlanMi.Infrastructure.Demo;

/// <summary>
/// Demo kliniğinin metinleri. Hepsi kurgusaldır (klinik, hekim ve hasta adları gerçek kişileri temsil etmez) ve sağlık
/// tanıtım kurallarına uyar: fiyat, indirim, "garanti", üstünlük iddiası, teşekkür/memnuniyet ifadesi yok
/// (bir entegrasyon testi metinleri <c>ContentChecker</c> ile denetler).
/// </summary>
public static class DemoContent
{
    public const string Slug = "demo";
    public const string ClinicName = "Papatya Diş Kliniği";
    /// <summary>Yalnızca Development'ta (Demo__Password verilmezse). Başka ortamda reddedilir: <see cref="DemoSeedPolicy"/>.</summary>
    public const string DevPassword = "Demo-Sifre-2026";
    public const string AdminEmail = "yonetici@demo.planmi.local";
    public const string DentistEmail = "hekim@demo.planmi.local";
    public const string ReceptionistEmail = "sekreter@demo.planmi.local";

    internal static LocalizedText L(string tr, string en) => new() { Tr = tr, En = en };

    public static readonly LocalizedText Tagline = L(
        "Kadıköy'de ağız ve diş sağlığı için randevu ve bilgi",
        "Dental care appointments and information in Kadıköy");

    public static readonly LocalizedText About = L(
        "Papatya Diş Kliniği, Kadıköy'de hizmet veren bir ağız ve diş sağlığı kliniğidir. Muayene, dolgu, kanal tedavisi, diş taşı " +
        "temizliği, diş çekimi, implant ve ortodonti kontrolü gibi tedaviler sunulmaktadır.\n\n" +
        "Kliniğimizde iki tedavi ünitesi bulunur. Randevunuzu bu sayfadan online alabilir ya da bilgi için kliniğimizi arayabilirsiniz. " +
        "Tedavi planınız, hekiminizin muayenesinin ardından sizinle birlikte belirlenir.\n\n" +
        "Bu sayfa PlanMi demosu için hazırlanmıştır; klinik ve hekimler kurgusaldır.",
        "Papatya Dental Clinic is a dental clinic in Kadıköy, Istanbul. Treatments offered include examinations, fillings, root canal " +
        "treatment, scaling, tooth extraction, dental implants and orthodontic check-ups.\n\n" +
        "The clinic has two treatment units. You can book an appointment online on this page or call the clinic for information. " +
        "Your treatment plan is agreed with you after an examination by your dentist.\n\n" +
        "This page was prepared for the PlanMi demo; the clinic and its dentists are fictional.");

    public static readonly LocalizedText SeoTitle = L("Papatya Diş Kliniği | Kadıköy, İstanbul", "Papatya Dental Clinic | Kadıköy, Istanbul");

    public static readonly LocalizedText SeoDescription = L(
        "Kadıköy'deki Papatya Diş Kliniği: muayene, dolgu, kanal tedavisi, implant ve ortodonti. Online randevu alabilirsiniz.",
        "Papatya Dental Clinic in Kadıköy: examinations, fillings, root canal treatment, implants and orthodontics. Book online.");

    /// <summary>Varsayılan tedavi türlerinin (ClinicDefaults) Türkçe adına göre açıklama ve iç fiyat.</summary>
    public static readonly IReadOnlyDictionary<string, (LocalizedText Description, decimal Price)> Treatments =
        new Dictionary<string, (LocalizedText, decimal)>
        {
            ["Muayene"] = (L("Ağız ve diş sağlığınızın genel değerlendirmesi. Gerekirse tedavi planı birlikte oluşturulur.",
                "A general assessment of your oral health. If needed, a treatment plan is agreed with you."), 800),
            ["Dolgu"] = (L("Çürük veya kırık nedeniyle madde kaybı olan dişin uygun dolgu malzemesiyle onarılması.",
                "Restoring a tooth that has lost structure due to decay or fracture with a suitable filling material."), 2000),
            ["Kanal tedavisi"] = (L("Dişin iç kısmındaki dokunun temizlenip kanalların doldurulması. Genellikle birkaç seansta tamamlanır.",
                "Cleaning the tissue inside the tooth and filling the canals. Usually completed over several sessions."), 4500),
            ["Diş taşı temizliği"] = (L("Diş yüzeylerinde biriken diş taşının temizlenmesi ve ağız bakımı önerileri.",
                "Removal of tartar from tooth surfaces, with advice on oral care."), 1200),
            ["Diş çekimi"] = (L("Muayene ve gerekli görüntüleme sonrasında hekiminizin uygun gördüğü dişin çekimi.",
                "Extraction of a tooth when your dentist considers it necessary after examination and imaging."), 1500),
            ["İmplant"] = (L("Eksik diş yerine çene kemiğine yerleştirilen yapay kök. Uygunluk muayene ile değerlendirilir.",
                "An artificial root placed in the jaw bone to replace a missing tooth. Suitability is assessed at an examination."), 25000),
            ["Ortodonti kontrolü"] = (L("Devam eden ortodontik tedavinin düzenli kontrolü ve gerekli ayarlamalar.",
                "Regular check-up of ongoing orthodontic treatment and any adjustments needed."), 900),
            ["Acil muayene (ağrı, şişlik, kanama)"] = (L("Ağrı, şişlik veya kanama gibi durumlarda kliniği arayarak acil muayene için bilgi alabilirsiniz.",
                "For pain, swelling or bleeding, please call the clinic for an urgent examination."), 1000),
        };

    public sealed record DemoDentist(string FullName, string Title, LocalizedText Specialty, LocalizedText Education, LocalizedText Bio,
        int ExperienceYears, string[] Treatments, DayOfWeek[] Days);

    public static readonly DemoDentist[] Dentists =
    [
        new("Elif Kaya", "Dt.",
            L("Endodonti", "Endodontics"),
            L("Örnek Üniversitesi Diş Hekimliği Fakültesi", "Örnek University Faculty of Dentistry"),
            L("Dt. Elif Kaya, kanal tedavisi ve koruyucu diş hekimliği alanlarında çalışmaktadır. 9 yıllık mesleki deneyime sahiptir.",
              "Dt. Elif Kaya works in root canal treatment and preventive dentistry. She has 9 years of professional experience."),
            9, ["Muayene", "Dolgu", "Kanal tedavisi", "Diş taşı temizliği", "Acil muayene (ağrı, şişlik, kanama)"],
            [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday]),
        new("Mehmet Arslan", "Dr. Dt.",
            L("Ağız, Diş ve Çene Cerrahisi", "Oral and Maxillofacial Surgery"),
            L("Örnek Üniversitesi, Ağız, Diş ve Çene Cerrahisi doktora programı", "Örnek University, PhD in Oral and Maxillofacial Surgery"),
            L("Dr. Dt. Mehmet Arslan, diş çekimi ve implant uygulamaları alanında çalışmaktadır. 14 yıllık mesleki deneyime sahiptir.",
              "Dr. Mehmet Arslan works in tooth extraction and dental implants. He has 14 years of professional experience."),
            14, ["Muayene", "Dolgu", "Diş çekimi", "İmplant", "Acil muayene (ağrı, şişlik, kanama)"],
            [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday]),
        new("Zeynep Çelik", "Dt.",
            L("Ortodonti", "Orthodontics"),
            L("Örnek Üniversitesi Diş Hekimliği Fakültesi, Ortodonti uzmanlığı", "Örnek University Faculty of Dentistry, Orthodontics specialty"),
            L("Dt. Zeynep Çelik, ortodontik tedavi ve kontrol randevularını yürütmektedir. 6 yıllık mesleki deneyime sahiptir.",
              "Dt. Zeynep Çelik carries out orthodontic treatment and check-ups. She has 6 years of professional experience."),
            6, ["Muayene", "Ortodonti kontrolü", "Diş taşı temizliği"],
            [DayOfWeek.Tuesday, DayOfWeek.Thursday, DayOfWeek.Saturday]),
    ];

    public static readonly (LocalizedText Question, LocalizedText Answer)[] Faqs =
    [
        (L("Online randevuyu nasıl alırım?", "How do I book an appointment online?"),
         L("Bu sayfadaki \"Randevu Al\" düğmesiyle tedaviyi, hekimi ve saati seçersiniz. E-postanıza gelen 6 haneli kodu girince randevunuz oluşur.",
           "Use the \"Book an appointment\" button on this page to choose a treatment, dentist and time. Your appointment is created once you enter the 6-digit code sent to your e-mail.")),
        (L("Randevumu nasıl iptal eder veya değiştiririm?", "How do I cancel or change my appointment?"),
         L("Onay e-postasındaki \"Randevumu yönet\" bağlantısından, randevuya 24 saatten fazla varsa iptal edebilir veya saati değiştirebilirsiniz. Daha kısa sürede kliniği arayın.",
           "Use the \"Manage my appointment\" link in your confirmation e-mail to cancel or reschedule up to 24 hours before. Within 24 hours, please call the clinic.")),
        (L("İlk muayeneye ne getirmeliyim?", "What should I bring to my first visit?"),
         L("Kimlik belgenizi ve varsa daha önce çekilmiş röntgenlerinizi ya da kullandığınız ilaçların listesini getirebilirsiniz.",
           "Please bring an ID and, if available, previous X-rays or a list of medicines you take.")),
        (L("Acil bir durumda ne yapmalıyım?", "What should I do in an emergency?"),
         L("Şişlik, durmayan kanama veya dayanılmaz ağrı gibi durumlarda online randevu beklemeden kliniği telefonla arayın.",
           "For swelling, bleeding that does not stop or severe pain, please call the clinic instead of waiting for an online appointment.")),
        (L("Klinikte hangi dillerde hizmet veriliyor?", "Which languages are spoken at the clinic?"),
         L("Türkçe ve İngilizce hizmet verilmektedir.", "Turkish and English are spoken.")),
    ];

    /// <summary>Kurgusal hastalar: (ad, İngilizce mi). E-posta ve telefon seeder'da üretilir (example.com, 0555 000 …).</summary>
    public static readonly (string Name, bool English)[] Patients =
    [
        ("Ahmet Yıldız", false), ("Ayşe Demir", false), ("Mustafa Şahin", false), ("Fatma Kılıç", false), ("Emre Koç", false),
        ("Zehra Aksoy", false), ("Burak Öztürk", false), ("Selin Aydın", false), ("Hakan Polat", false), ("Merve Erdoğan", false),
        ("Oğuz Kara", false), ("Ceren Güneş", false), ("Kerem Doğan", false), ("Ebru Çetin", false), ("Tolga Kurt", false),
        ("Derya Özdemir", false), ("Serkan Arslan", false), ("Gizem Yalçın", false), ("Volkan Aslan", false), ("İrem Taş", false),
        ("Cem Bulut", false), ("Nazlı Uçar", false), ("Barış Ekinci", false), ("Pınar Sarı", false), ("Ufuk Tekin", false),
        ("Damla Keskin", false), ("Onur Acar", false), ("Esra Uysal", false), ("Murat Koçak", false), ("Gamze Sönmez", false),
        ("Arda Karaca", false), ("Büşra Turan", false), ("Levent Er", false), ("Şule Altın", false), ("Yusuf Bozkurt", false),
        ("Emma Wilson", true), ("Daniel Novak", true), ("Sofia Rossi", true), ("Lukas Weber", true), ("Hannah Miller", true),
    ];

    /// <summary>Açık rızalı online randevulardaki örnek şikâyet metinleri (yalnızca klinik personeli görür).</summary>
    public static readonly string[] Complaints =
    [
        "Sol alt azı dişimde soğuk su içince hassasiyet oluyor.",
        "Dolgum düştü, yemek yerken takılıyor.",
        "Diş etlerim fırçalarken biraz kanıyor, kontrol olmak istiyorum.",
        "Sağ üst dişimde ara ara zonklama oluyor.",
        "Diş taşı temizliği ve genel kontrol istiyorum.",
    ];

    public static readonly string[] CancelReasons =
    [
        "Hasta telefonla iptal etti.",
        "Hasta online iptal etti.",
        "Hasta başka bir gün istedi.",
    ];

    public static readonly string[] Notes =
    [
        "6 ay sonra kontrol önerildi.",
        "Hasta bir sonraki seans için bilgilendirildi.",
        "Ağız bakımı önerileri verildi.",
    ];

    /// <summary>İç memnuniyet anketi yorumları (yalnızca panelde; nötr, sağlık bilgisi içermez). Puan aralığı ile eşleşir.</summary>
    public static readonly (int MinScore, string Tr, string En)[] SurveyComments =
    [
        (4, "Randevu saatinde alındım, bekleme olmadı.", "I was seen on time with no waiting."),
        (4, "Hekim yapılacak işlemi adım adım anlattı.", "The dentist explained each step."),
        (3, "Resepsiyonla iletişim kolaydı.", "It was easy to reach the front desk."),
        (1, "Bekleme süresi uzundu.", "The waiting time was long."),
        (1, "Yakınlarda park yeri bulmak zordu.", "Parking nearby was hard to find."),
    ];
}
