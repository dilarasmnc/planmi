using PlanMi.Domain.Common;
using PlanMi.Domain.Enums;

namespace PlanMi.Domain.Entities;

/// <summary>Kliniğin herkese açık tanıtım sayfası (/klinik/{slug}). Klinik başına bir kayıt; içerik TR/EN.</summary>
public class ClinicPage : Entity, IClinicScoped
{
    public Guid ClinicId { get; set; }
    public bool IsPublished { get; set; }
    public DateTime? PublishedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public LocalizedText Tagline { get; set; } = new();
    public LocalizedText About { get; set; } = new();
    public LocalizedText SeoTitle { get; set; } = new();
    public LocalizedText SeoDescription { get; set; } = new();
    public string? LogoUrl { get; set; }
    public string? LogoPath { get; set; }
    public string? CoverUrl { get; set; }
    public string? CoverPath { get; set; }
    /// <summary>Konum (enlem/boylam) varsa haritayı göster.</summary>
    public bool ShowMap { get; set; } = true;
}

public class ClinicPageSection : Entity, IClinicScoped
{
    public Guid ClinicId { get; set; }
    public PageSectionKey Key { get; set; }
    public bool IsVisible { get; set; } = true;
    public int DisplayOrder { get; set; }
}

public class ClinicSocialLink : Entity, IClinicScoped
{
    public Guid ClinicId { get; set; }
    public SocialPlatform Platform { get; set; }
    public string Url { get; set; } = "";
    public int DisplayOrder { get; set; }
}

/// <summary>Galeri görseli: yalnızca klinik/ekip/ortam. Hasta ve tedavi öncesi/sonrası görseli yasak (yönetmelik).</summary>
public class GalleryImage : Entity, IClinicScoped
{
    public Guid ClinicId { get; set; }
    public string Url { get; set; } = "";
    public string StoragePath { get; set; } = "";
    /// <summary>Açıklama; herkese açık sayfada görselin alternatif metni olarak da kullanılır.</summary>
    public LocalizedText Caption { get; set; } = new();
    public int DisplayOrder { get; set; }
}

public class Faq : Entity, IClinicScoped
{
    public Guid ClinicId { get; set; }
    public LocalizedText Question { get; set; } = new();
    public LocalizedText Answer { get; set; } = new();
    public bool IsActive { get; set; } = true;
    public int DisplayOrder { get; set; }
}

/// <summary>
/// AI içerik asistanının ürettiği taslak (3.7). Sayfaya/hekime/tedaviye HİÇBİR ZAMAN kendiliğinden yazılmaz: yönetici
/// taslağı düzenleyip "Uygula" deyince yalnızca düzenleyicideki alana aktarılır, sayfa ancak "Kaydet" ile değişir.
/// </summary>
public class AiContentDraft : Entity, IClinicScoped
{
    public Guid ClinicId { get; set; }
    public ContentTarget Target { get; set; }
    /// <summary>Tedavi türü veya hekim (TreatmentDescription/DentistBio); diğerlerinde boş.</summary>
    public Guid? TargetId { get; set; }
    public Language Language { get; set; }
    /// <summary>SSS'de soru; diğer hedeflerde boş.</summary>
    public string? Question { get; set; }
    public string Text { get; set; } = "";
    public AiDraftStatus Status { get; set; } = AiDraftStatus.Pending;
    public string Provider { get; set; } = "";
    public Guid? CreatedByUserId { get; set; }
    public Guid? ResolvedByUserId { get; set; }
    public DateTime? ResolvedAtUtc { get; set; }
    /// <summary>Yönetici "Uygula"dan önce taslağı değiştirdi mi.</summary>
    public bool EditedBeforeApply { get; set; }
}
