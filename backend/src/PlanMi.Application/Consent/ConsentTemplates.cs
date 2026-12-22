using System.Text.RegularExpressions;
using PlanMi.Domain.Common;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;

namespace PlanMi.Application.Consent;

/// <summary>
/// Devora'nın varsayılan KVKK şablonları ve metin alanları. Metinlerdeki <c>{klinik_adi}</c> gibi alanlar her gösterimde
/// kliniğin güncel ayarlarından doldurulur: iletişim bilgisi değişince metnin yeni sürümü gerekmez, başvuru adresi hep
/// günceldir. Metnin kendisi (amaçlar, hukuki sebepler, aktarım…) sürümle sabitlenir.
/// Biçim: boş satır = paragraf, "## " = başlık, "- " = madde (HTML yok; istemci düz metin olarak çizer).
/// <para><b>Hukukçu teyidi bekleniyor</b> (CLAUDE.md → Yapılacaklar). Şablon değişirse <see cref="TemplateVersion"/> artırılır.</para>
/// </summary>
public static partial class ConsentTemplates
{
    public const string TemplateVersion = "2026.3";
    public const int MaxBodyLength = 20000;

    /// <summary>Metinde kullanılabilen alanlar (panelde ipucu olarak listelenir).</summary>
    public static readonly string[] Fields =
        ["klinik_adi", "klinik_adresi", "klinik_telefonu", "klinik_eposta", "hasta_verisi_saklama_ay", "sikayet_saklama_gun", "yedek_saklama_gun"];

    // Unicode harfler dahil: {klinik_adı} gibi Türkçe karakterli yazım hataları da yakalanır.
    [GeneratedRegex(@"\{([\p{L}\p{N}_]+)\}")]
    private static partial Regex FieldPattern();

    /// <summary>Tanımsız alan adları (yazım hatası: <c>{klinik_adı}</c> gibi). Boşsa metin geçerlidir.</summary>
    public static IReadOnlyList<string> UnknownFields(string? body) =>
        body is null ? [] : FieldPattern().Matches(body).Select(m => m.Groups[1].Value).Where(f => !Fields.Contains(f)).Distinct().ToList();

    /// <summary>Alanları kliniğin güncel bilgileriyle doldurur. Boş bilgi "—" olur.</summary>
    public static string Render(string body, Clinic c, Language lang) => FieldPattern().Replace(body, m => m.Groups[1].Value switch
    {
        "klinik_adi" => c.Name,
        "klinik_adresi" => Or(string.Join(", ", new[] { c.Address, string.Join(" / ", new[] { c.District, c.City }.Where(x => !string.IsNullOrWhiteSpace(x))) }
            .Where(x => !string.IsNullOrWhiteSpace(x)))),
        "klinik_telefonu" => Or(c.Phone),
        "klinik_eposta" => Or(c.Email),
        "hasta_verisi_saklama_ay" => c.PatientDataRetentionMonths.ToString(),
        "sikayet_saklama_gun" => c.ComplaintRetentionDays.ToString(),
        "yedek_saklama_gun" => Privacy.DataRetention.BackupRetentionDays.ToString(),
        _ => m.Value,
    });

    public static LocalizedText Render(LocalizedText body, Clinic c) => new()
    {
        Tr = body.Tr is null ? null : Render(body.Tr, c, Language.Tr),
        En = string.IsNullOrWhiteSpace(body.En) ? null : Render(body.En, c, Language.En),
    };

    private static string Or(string? v) => string.IsNullOrWhiteSpace(v) ? "—" : v.Trim();

    public static LocalizedText For(ConsentTextKind kind) => kind switch
    {
        ConsentTextKind.InformationNotice => new() { Tr = NoticeTr, En = NoticeEn },
        ConsentTextKind.ExplicitConsent => new() { Tr = ConsentTr, En = ConsentEn },
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>Satır sonlarını ve kenar boşluklarını eşitler (değişmemiş metni yeni sürüm saymamak için).</summary>
    public static string Normalize(string? v) => (v ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Trim();

    public static bool IsTemplate(ConsentTextKind kind, LocalizedText body)
    {
        var t = For(kind);
        return Normalize(body.Tr) == Normalize(t.Tr) && Normalize(body.En) == Normalize(t.En);
    }

    private const string NoticeTr = """
        ## Veri sorumlusu
        Bu aydınlatma metni, 6698 sayılı Kişisel Verilerin Korunması Kanunu'nun ("KVKK") 10. maddesi uyarınca veri sorumlusu sıfatıyla {klinik_adi} ("Klinik") tarafından hazırlanmıştır.

        - Adres: {klinik_adresi}
        - Telefon: {klinik_telefonu}
        - E-posta: {klinik_eposta}

        ## İşlenen kişisel veriler
        - Kimlik ve iletişim: adınız soyadınız, telefon numaranız ve e-posta adresiniz.
        - Randevu bilgileri: seçtiğiniz tedavi, hekim, tarih ve saat ile randevunun durumu.
        - Şikâyet bilgisi: randevu alırken kendi isteğinizle yazdığınız şikâyet açıklaması. Bu açıklama sağlık verisi niteliğinde olabilir.
        - İşlem güvenliği: randevu ve onay işlemlerinin tarihi, saati ve IP adresi.

        Röntgen, tahlil sonucu gibi sağlık belgeleri bu sistem üzerinden alınmaz.

        ## İşleme amaçları
        - Randevunuzun oluşturulması, onaylanması, değiştirilmesi ve iptal edilmesi,
        - Randevu onayı, hatırlatma ve değişiklik bildirimlerinin e-postayla gönderilmesi,
        - Uygun tedavi ve hekim planlamasının yapılması,
        - Sizinle iletişim kurulması ve taleplerinizin yanıtlanması,
        - Tamamlanan randevudan sonra hizmet kalitesini ölçmek için isteğe bağlı memnuniyet anketi gönderilmesi,
        - Mevzuattan doğan yükümlülüklerin yerine getirilmesi ve işlem güvenliğinin sağlanması.

        ## Hukuki sebepler
        Kişisel verileriniz KVKK'nın 5. maddesinin 2. fıkrasında yer alan; bir sözleşmenin kurulması veya ifasıyla doğrudan doğruya ilgili olması (c), veri sorumlusunun hukuki yükümlülüğünü yerine getirebilmesi (ç) ve temel hak ve özgürlüklerinize zarar vermemek kaydıyla veri sorumlusunun meşru menfaati (f) hukuki sebeplerine dayanılarak işlenir.

        Sağlık verisi niteliğindeki şikâyet bilgisi, KVKK'nın 6. maddesinin 3. fıkrası uyarınca tıbbi teşhis, tedavi ve bakım hizmetlerinin yürütülmesi ile sağlık hizmetlerinin planlanması ve yönetimi amacıyla sır saklama yükümlülüğü altındaki kişilerce veya açık rızanıza dayanılarak işlenir.

        ## Toplama yöntemi
        Kişisel verileriniz online randevu formu aracılığıyla elektronik ortamda ya da Klinik personeline telefonla veya yüz yüze bildirmeniz yoluyla toplanır.

        ## Aktarım
        Kişisel verileriniz yalnızca yukarıdaki amaçlarla sınırlı olmak üzere;
        - Randevu sistemini sağlayan yazılım hizmet sağlayıcısına (veri işleyen sıfatıyla) ve onun kullandığı barındırma ve e-posta gönderim hizmeti sağlayıcılarına,
        - Ayrıca açık rıza vermeniz halinde, şikâyet açıklamanız uygun randevu türünü önermek amacıyla ad, telefon ve e-posta gibi kişisel bilgiler çıkarıldıktan sonra yurt dışındaki yapay zekâ hizmet sağlayıcılarına,
        - Talep halinde kanunen yetkili kamu kurum ve kuruluşlarına

        aktarılabilir. Hizmet sağlayıcıların sunucuları yurt dışında bulunabilir; bu durumda aktarım KVKK'nın 9. maddesine uygun olarak yapılır.

        ## Saklama süresi
        Kimlik, iletişim ve randevu bilgileriniz son randevunuzdan itibaren {hasta_verisi_saklama_ay} ay saklanır. Şikâyet açıklamaları ve memnuniyet anketi yorumları {sikayet_saklama_gun} gün sonra otomatik olarak silinir. Süre sonunda verileriniz silinir veya anonim hale getirilir; randevu istatistikleri kimliğiniz olmadan tutulmaya devam edebilir. Silinen veya anonim hale getirilen veriler, sistem yedeklerinden de en geç {yedek_saklama_gun} gün içinde kendiliğinden kalkar.

        ## Haklarınız
        KVKK'nın 11. maddesi uyarınca; kişisel verilerinizin işlenip işlenmediğini öğrenme, işlenmişse bilgi talep etme, işlenme amacını ve amacına uygun kullanılıp kullanılmadığını öğrenme, yurt içinde veya yurt dışında aktarıldığı üçüncü kişileri bilme, eksik veya yanlış işlenmişse düzeltilmesini, KVKK'nın 7. maddesindeki şartlar çerçevesinde silinmesini veya yok edilmesini isteme, bu işlemlerin aktarıldığı üçüncü kişilere bildirilmesini isteme, işlenen verilerin münhasıran otomatik sistemlerle analiz edilmesi suretiyle aleyhinize bir sonucun ortaya çıkmasına itiraz etme ve kanuna aykırı işleme sebebiyle zarara uğramanız halinde zararın giderilmesini talep etme haklarına sahipsiniz.

        Randevu e-postalarınızdaki güvenli bağlantıyla verilerinizin silinmesini talep edebilirsiniz. Diğer talepleriniz için {klinik_adresi} adresine yazılı olarak veya {klinik_eposta} adresine e-postayla başvurabilirsiniz. Başvurunuz en geç 30 gün içinde ücretsiz olarak sonuçlandırılır.
        """;

    private const string NoticeEn = """
        ## Data controller
        This privacy notice has been prepared by {klinik_adi} (the "Clinic") as the data controller under Article 10 of the Turkish Personal Data Protection Law No. 6698 ("KVKK").

        - Address: {klinik_adresi}
        - Phone: {klinik_telefonu}
        - Email: {klinik_eposta}

        ## Personal data we process
        - Identity and contact: your full name, phone number and email address.
        - Appointment details: the treatment, dentist, date and time you choose and the status of the appointment.
        - Complaint: the description of your complaint that you choose to write when booking. This description may qualify as health data.
        - Transaction security: the date, time and IP address of booking and consent actions.

        Health documents such as X-rays or test results are not collected through this system.

        ## Purposes
        - Creating, confirming, changing and cancelling your appointment,
        - Sending appointment confirmations, reminders and change notifications by email,
        - Planning the appropriate treatment and dentist,
        - Contacting you and responding to your requests,
        - Sending an optional satisfaction survey after a completed appointment to measure service quality,
        - Fulfilling legal obligations and ensuring transaction security.

        ## Legal grounds
        Your personal data are processed on the legal grounds in Article 5(2) of the KVKK: processing is directly related to the establishment or performance of a contract (c), necessary for the data controller to fulfil its legal obligations (ç), and necessary for the legitimate interests of the data controller provided that your fundamental rights and freedoms are not harmed (f).

        Complaint information that qualifies as health data is processed under Article 6(3) of the KVKK by persons under a duty of confidentiality for the purposes of medical diagnosis, treatment and care and the planning and management of health services, or on the basis of your explicit consent.

        ## How we collect your data
        Your personal data are collected electronically through the online booking form, or when you provide them to Clinic staff by phone or in person.

        ## Transfers
        Your personal data may be transferred, only for the purposes above, to:
        - the software service provider that operates the booking system (as data processor) and the hosting and email delivery providers it uses,
        - if you give separate explicit consent, AI service providers located abroad, to which your complaint description is sent, after personal details such as name, phone and email have been removed, to suggest a suitable appointment type,
        - authorised public authorities, upon request.

        The servers of these providers may be located abroad; in that case the transfer is carried out in accordance with Article 9 of the KVKK.

        ## Retention
        Your identity, contact and appointment details are kept for {hasta_verisi_saklama_ay} months from your last appointment. Complaint descriptions and satisfaction survey comments are deleted automatically after {sikayet_saklama_gun} days. At the end of these periods your data are deleted or anonymised; appointment statistics may be kept without your identity. Deleted or anonymised data also disappear automatically from system backups within {yedek_saklama_gun} days at the latest.

        ## Your rights
        Under Article 11 of the KVKK you have the right to learn whether your personal data are processed and to request information about it; to learn the purpose of processing and whether data are used accordingly; to know the third parties to whom data are transferred in Turkey or abroad; to request correction of incomplete or inaccurate data; to request deletion or destruction under Article 7 of the KVKK; to request that these actions be notified to the third parties to whom data were transferred; to object to a result against you arising exclusively from automated analysis; and to claim compensation for damage caused by unlawful processing.

        You can request deletion of your data using the secure link in your appointment emails. For other requests, you may write to {klinik_adresi} or email {klinik_eposta}. Your request will be answered free of charge within 30 days at the latest.
        """;

    private const string ConsentTr = """
        ## Açık rıza beyanı
        {klinik_adi} tarafından hazırlanan KVKK Aydınlatma Metni'ni okudum ve anladım.

        Randevu alırken kendi isteğimle yazdığım şikâyet açıklamasının (sağlık verisi niteliğinde olabilir), randevumun planlanması ve tedavi sürecimin yürütülmesi amacıyla {klinik_adi} tarafından işlenmesine ve bu amaçla randevu sisteminin hizmet sağlayıcılarına (sunucuları yurt dışında bulunabilir) aktarılmasına açık rızam ile onay veriyorum.

        Açık rıza vermek zorunlu değildir; vermemem randevu almama engel olmaz. Bu durumda şikâyet açıklaması yazmadan randevu alabilirim.

        ## Yapay zekâ ile randevu türü önerisi
        Bu onay ayrıca ve ayrı bir kutuyla istenir: Şikâyetimin, uygun randevu türünü önermek amacıyla yurt dışındaki bir yapay zekâ hizmetine gönderilmesine onay veriyorum.

        Gönderimden önce açıklamadaki telefon, e-posta ve benzeri kişisel bilgiler otomatik olarak çıkarılır; adım, telefonum ve e-postam gönderilmez. Bu onay da zorunlu değildir; vermezsem şikâyetim hiçbir dış hizmete gönderilmez ve tedavi türünü kendim seçerim. Öneri bir tanı değildir; kesin değerlendirmeyi hekim yapar.

        Açık rızamı dilediğim zaman {klinik_eposta} adresine bildirerek geri alabileceğimi biliyorum. Rızamı geri almam, geri alma tarihine kadar yapılan işlemleri etkilemez.
        """;

    private const string ConsentEn = """
        ## Explicit consent
        I have read and understood the KVKK Privacy Notice prepared by {klinik_adi}.

        I give my explicit consent to {klinik_adi} processing the complaint description I choose to write when booking (which may qualify as health data) for the purposes of planning my appointment and carrying out my treatment, and to its transfer for these purposes to the service providers of the booking system (whose servers may be located abroad).

        Giving explicit consent is not mandatory; not giving it does not prevent me from booking an appointment. In that case I can book without writing a complaint description.

        ## AI-assisted appointment type suggestion
        This consent is requested separately, with its own checkbox: I consent to my complaint being sent to an AI service located abroad in order to suggest a suitable appointment type.

        Before sending, phone numbers, email addresses and similar personal details in the description are removed automatically; my name, phone and email are not sent. This consent is not mandatory either; if I do not give it, my complaint is not sent to any external service and I choose the treatment type myself. The suggestion is not a diagnosis; the dentist makes the final assessment.

        I know that I can withdraw my consent at any time by notifying {klinik_eposta}. Withdrawal does not affect processing carried out before the date of withdrawal.
        """;
}
