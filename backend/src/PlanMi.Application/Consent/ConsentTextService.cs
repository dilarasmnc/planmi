using Microsoft.EntityFrameworkCore;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Clinics;
using PlanMi.Application.Common;
using PlanMi.Domain.Common;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;

namespace PlanMi.Application.Consent;

/// <summary>Sürüm özeti (geçmiş listesi).</summary>
public sealed record ConsentTextVersionDto(Guid Id, ConsentTextKind Kind, int Version, DateTime PublishedAtUtc,
    string? PublishedBy, bool IsTemplate);

/// <summary>Bir sürümün tam metni: <c>Body</c> alanlarıyla (düzenleyici için), <c>Rendered</c> klinik bilgileri doldurulmuş.</summary>
public sealed record ConsentTextDto(Guid Id, ConsentTextKind Kind, int Version, DateTime PublishedAtUtc, string? PublishedBy,
    bool IsTemplate, bool IsCurrent, LocalizedText Body, LocalizedText Rendered);

public sealed record ConsentTextsOverviewDto(IReadOnlyList<ConsentTextDto> Current, IReadOnlyList<ConsentTextVersionDto> History,
    IReadOnlyList<string> Fields, string TemplateVersion);

/// <summary>Panel uyarısı: Devora şablonu kliniğin metninde yeni sürüme yükseltildi (yönetici kapatana kadar).</summary>
public sealed record ConsentTemplateUpgradeNoticeDto(string TemplateVersion, DateTime UpgradedAtUtc);

public sealed record ConsentTemplateDto(ConsentTextKind Kind, string TemplateVersion, LocalizedText Body, LocalizedText Rendered);

/// <param name="BasedOnVersion">Düzenlemenin başladığı sürüm; bu arada yeni sürüm yayınlandıysa 409 <c>consentText.stale</c>.</param>
public sealed record PublishConsentTextRequest(ConsentTextKind Kind, LocalizedText? Body, int BasedOnVersion);

/// <summary>Herkese açık sayfadaki (ve 3.5'te randevu formundaki) yürürlükteki metin.</summary>
public sealed record PublicConsentTextDto(Guid Id, ConsentTextKind Kind, int Version, DateTime PublishedAtUtc, LocalizedText Body);
public sealed record PublicConsentTextsDto(string Slug, string Name, IReadOnlyList<PublicConsentTextDto> Texts);

/// <summary>
/// KVKK metinleri (aydınlatma, açık rıza). Sürümler değiştirilmez/silinmez; yeni sürüm yalnızca klinik yöneticisi
/// (veya düzenleme modundaki süper admin) tarafından yayınlanır ve audit'e yazılır. Personel okuyabilir
/// (hastayı bilgilendirmek için). Her klinikte her türün en az bir sürümü vardır (klinik oluşturulurken şablondan).
/// </summary>
public sealed class ConsentTextService(IAppDbContext db, ClinicAccess access, IAuditLogger audit)
{
    public static readonly ConsentTextKind[] Kinds = [ConsentTextKind.InformationNotice, ConsentTextKind.ExplicitConsent];

    /// <summary>Şablondan ilk sürümler (klinik oluşturma ve başlangıçtaki tamamlama için; tenant koruması çağıranda).</summary>
    public static IEnumerable<ConsentText> DefaultsFor(Guid clinicId) => Kinds.Select(k => new ConsentText
    {
        ClinicId = clinicId, Kind = k, Version = 1, Body = ConsentTemplates.For(k), TemplateVersion = ConsentTemplates.TemplateVersion,
    });

    public async Task<ConsentTextsOverviewDto> GetOverviewAsync(CancellationToken ct)
    {
        var clinic = await ClinicAsync(ct);
        var all = await db.ConsentTexts.AsNoTracking().OrderBy(x => x.Kind).ThenByDescending(x => x.Version).ToListAsync(ct);
        var names = await PublisherNamesAsync(all, ct);
        var current = all.GroupBy(x => x.Kind).Select(g => ToDto(g.First(), clinic, names, isCurrent: true)).ToList();
        var history = all.Select(x => new ConsentTextVersionDto(x.Id, x.Kind, x.Version, x.CreatedAtUtc, Name(names, x), x.TemplateVersion is not null)).ToList();
        return new(current, history, ConsentTemplates.Fields, ConsentTemplates.TemplateVersion);
    }

    /// <summary>Şablon yükseltme uyarısı; yalnızca yöneticiye döner (diğer personele null).</summary>
    public async Task<ConsentTemplateUpgradeNoticeDto?> GetUpgradeNoticeAsync(CancellationToken ct)
    {
        if (!access.IsAdmin) return null;
        var c = await db.Clinics.AsNoTracking().Where(x => x.Id == access.ClinicId)
            .Select(x => new { x.ConsentTemplateUpgradedTo, x.ConsentTemplateUpgradedAtUtc }).SingleAsync(ct);
        return c.ConsentTemplateUpgradedTo is { } v && c.ConsentTemplateUpgradedAtUtc is { } at ? new(v, at) : null;
    }

    /// <summary>Yönetici uyarıyı inceledi ve kapattı (audit'li).</summary>
    public async Task DismissUpgradeNoticeAsync(CancellationToken ct)
    {
        access.EnsureAdmin();
        var c = await db.Clinics.SingleAsync(x => x.Id == access.ClinicId, ct);
        if (c.ConsentTemplateUpgradedTo is null) return;
        audit.Add("consentText.templateUpgradeNoticeDismissed", nameof(Clinic), c.Id.ToString(), new { templateVersion = c.ConsentTemplateUpgradedTo });
        c.ConsentTemplateUpgradedTo = null;
        c.ConsentTemplateUpgradedAtUtc = null;
        await db.SaveChangesAsync(ct);
    }

    public async Task<ConsentTextDto> GetVersionAsync(Guid id, CancellationToken ct)
    {
        var t = await db.ConsentTexts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new NotFoundAppException("consentText.notFound");
        var latest = await db.ConsentTexts.Where(x => x.Kind == t.Kind).MaxAsync(x => x.Version, ct);
        return ToDto(t, await ClinicAsync(ct), await PublisherNamesAsync([t], ct), t.Version == latest);
    }

    /// <summary>Devora şablonu ("Şablondan başla"): alanlarıyla birlikte ve klinik bilgileriyle doldurulmuş önizleme.</summary>
    public async Task<ConsentTemplateDto> GetTemplateAsync(ConsentTextKind kind, CancellationToken ct)
    {
        EnsureKind(kind);
        var body = ConsentTemplates.For(kind);
        return new(kind, ConsentTemplates.TemplateVersion, body, ConsentTemplates.Render(body, await ClinicAsync(ct)));
    }

    public async Task<ConsentTextDto> PublishAsync(PublishConsentTextRequest r, CancellationToken ct)
    {
        access.EnsureAdmin();
        EnsureKind(r.Kind);
        var body = Localized.Clean(r.Body, "body", ConsentTemplates.MaxBodyLength);
        // Türkçe metin zorunlu (hasta arayüzü varsayılan TR; boş EN, TR'ye düşer).
        if (body.Tr is null)
            throw new ValidationAppException("validation.required", "body.tr required",
                new Dictionary<string, string[]> { ["body.tr"] = ["validation.required"] });
        body.Tr = ConsentTemplates.Normalize(body.Tr);
        body.En = string.IsNullOrWhiteSpace(body.En) ? null : ConsentTemplates.Normalize(body.En);
        var unknown = ConsentTemplates.UnknownFields(body.Tr).Concat(ConsentTemplates.UnknownFields(body.En)).Distinct().ToList();
        if (unknown.Count > 0)
            throw new ValidationAppException("consentText.unknownField", "Unknown field",
                new Dictionary<string, string[]> { ["body"] = unknown.Select(f => $"{{{f}}}").ToArray() });

        var current = await db.ConsentTexts.Where(x => x.Kind == r.Kind).OrderByDescending(x => x.Version).FirstOrDefaultAsync(ct);
        var currentVersion = current?.Version ?? 0;
        if (r.BasedOnVersion != currentVersion) throw new ConflictAppException("consentText.stale", "A newer version was published");
        if (current is not null && ConsentTemplates.Normalize(current.Body.Tr) == body.Tr
            && ConsentTemplates.Normalize(current.Body.En) == ConsentTemplates.Normalize(body.En))
            throw new ValidationAppException("consentText.unchanged", "Text is unchanged");

        var t = new ConsentText
        {
            Kind = r.Kind, Version = currentVersion + 1, Body = body, PublishedByUserId = access.UserId,
            TemplateVersion = ConsentTemplates.IsTemplate(r.Kind, body) ? ConsentTemplates.TemplateVersion : null,
        };
        db.ConsentTexts.Add(t);
        audit.Add("consentText.publish", nameof(ConsentText), t.Id.ToString(), new { kind = r.Kind.ToString(), t.Version });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Aynı anda iki yayın: benzersiz (klinik, tür, sürüm) dizini ikincisini reddeder.
            throw new ConflictAppException("consentText.stale", "A newer version was published");
        }
        return await GetVersionAsync(t.Id, ct);
    }

    /// <summary>
    /// Kayıt anında yürürlükteki sürümler (ConsentRecords bağlantısı için). `clinicId` verilirse tenant filtresi atlanır
    /// (herkese açık online akış). Her klinikte iki metin de vardır (oluşturmada + DbInitializer); yoksa sunucu hatasıdır.
    /// </summary>
    public async Task<(Guid Notice, Guid Consent)> CurrentIdsAsync(CancellationToken ct, Guid? clinicId = null)
    {
        var q = clinicId is { } cid ? db.ConsentTexts.IgnoreQueryFilters().Where(x => x.ClinicId == cid) : db.ConsentTexts;
        var all = await q.AsNoTracking().Select(x => new { x.Kind, x.Version, x.Id }).ToListAsync(ct);
        Guid Latest(ConsentTextKind k) => all.Where(x => x.Kind == k).OrderByDescending(x => x.Version).Select(x => (Guid?)x.Id).FirstOrDefault()
            ?? throw new InvalidOperationException($"Clinic has no {k} text");
        return (Latest(ConsentTextKind.InformationNotice), Latest(ConsentTextKind.ExplicitConsent));
    }

    /// <summary>Onay kayıtları: tür başına ayrı satır, gösterilen metin sürümüyle.</summary>
    public static IEnumerable<ConsentRecord> Records(Guid clinicId, Guid patientId, Guid appointmentId, ConsentChannel channel,
        Guid? userId, string? ip, Guid noticeId, Guid consentId, bool explicitConsent, bool? aiTransfer)
    {
        ConsentRecord R(ConsentKind k, bool granted, Guid textId) => new()
        {
            ClinicId = clinicId, PatientId = patientId, AppointmentId = appointmentId, Channel = channel,
            RecordedByUserId = userId, IpAddress = ip, Kind = k, Granted = granted, ConsentTextId = textId,
        };
        yield return R(ConsentKind.InformationNoticeAcknowledged, true, noticeId);
        yield return R(ConsentKind.ExplicitConsent, explicitConsent, consentId);
        // AI aktarımı yalnızca sorulduğu akışta (online) kaydedilir.
        if (aiTransfer is { } ai) yield return R(ConsentKind.AiTransfer, ai, consentId);
    }

    /// <summary>
    /// Herkese açık okuma (anonim): yalnızca aktif klinik ve yayındaki tanıtım sayfası; aksi 404. Tenant filtresi
    /// bilinçli olarak atlanır ve her sorgu açıkça ClinicId ile süzülür.
    /// </summary>
    public async Task<PublicConsentTextsDto> GetPublicAsync(string slug, CancellationToken ct)
    {
        var s = slug.Trim().ToLowerInvariant();
        var clinic = await db.Clinics.AsNoTracking().FirstOrDefaultAsync(c => c.Slug == s && c.Status == ClinicStatus.Active, ct)
            ?? throw new NotFoundAppException("page.notFound");
        var published = await db.ClinicPages.IgnoreQueryFilters().AnyAsync(p => p.ClinicId == clinic.Id && p.IsPublished, ct);
        if (!published) throw new NotFoundAppException("page.notFound");
        var texts = await db.ConsentTexts.IgnoreQueryFilters().AsNoTracking().Where(x => x.ClinicId == clinic.Id)
            .OrderBy(x => x.Kind).ThenByDescending(x => x.Version).ToListAsync(ct);
        var current = texts.GroupBy(x => x.Kind).Select(g => g.First())
            .Select(x => new PublicConsentTextDto(x.Id, x.Kind, x.Version, x.CreatedAtUtc, ConsentTemplates.Render(x.Body, clinic)))
            .ToList();
        return new(clinic.Slug, clinic.Name, current);
    }

    private static void EnsureKind(ConsentTextKind kind)
    {
        if (!Kinds.Contains(kind)) throw new ValidationAppException("consentText.invalidKind");
    }

    private Task<Clinic> ClinicAsync(CancellationToken ct) =>
        db.Clinics.AsNoTracking().FirstAsync(c => c.Id == access.ClinicId, ct);

    private async Task<Dictionary<Guid, string>> PublisherNamesAsync(IEnumerable<ConsentText> texts, CancellationToken ct)
    {
        var ids = texts.Where(x => x.PublishedByUserId is not null).Select(x => x.PublishedByUserId!.Value).Distinct().ToList();
        if (ids.Count == 0) return [];
        // Süper admin (düzenleme modu) de yayınlayabilir: kullanıcı tablosu kliniğe göre süzülmez.
        return await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
    }

    private static string? Name(Dictionary<Guid, string> names, ConsentText t) =>
        t.PublishedByUserId is { } id && names.TryGetValue(id, out var n) ? n : null;

    private static ConsentTextDto ToDto(ConsentText t, Clinic clinic, Dictionary<Guid, string> names, bool isCurrent) =>
        new(t.Id, t.Kind, t.Version, t.CreatedAtUtc, Name(names, t), t.TemplateVersion is not null, isCurrent,
            Localized.Copy(t.Body), ConsentTemplates.Render(t.Body, clinic));
}
