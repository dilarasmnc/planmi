using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Ai;
using PlanMi.Application.Clinics;
using PlanMi.Application.Common;
using PlanMi.Domain.Common;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;

namespace PlanMi.Application.Pages;

public sealed record CreateContentDraftRequest(ContentTarget Target, Guid? TargetId, Language Language, string? Notes);

public sealed record ContentDraftDto(Guid Id, ContentTarget Target, Guid? TargetId, Language Language, string? Question, string Text,
    IReadOnlyList<ContentFinding> Findings, string Provider);

/// <summary>Yöneticinin (düzenlediği) son hali; yalnızca kayıt/uyarı için — sayfaya yazmaz.</summary>
public sealed record ApplyContentDraftRequest(string? Question, string Text);

public sealed record ApplyContentDraftResult(IReadOnlyList<ContentFinding> Findings);

public sealed record ContentCheckRequest(Dictionary<string, string?> Texts);

public sealed record ContentCheckResponse(Dictionary<string, IReadOnlyList<ContentFinding>> Findings);

public sealed record ContentAssistantInfo(bool Enabled);

/// <summary>
/// AI içerik asistanı (3.7). Kurallar:
/// - Yalnızca yönetici kullanır (sayfa/hekim/tedavi metinlerini yalnızca yönetici yazar).
/// - AI'a yalnızca klinik ve hekim bilgisi gider (<see cref="ContentFacts"/>); hasta tablosu hiç sorgulanmaz. Yöneticinin
///   notu <see cref="PersonalDataScrubber"/>'dan geçer.
/// - Taslak AiContentDrafts'ta ayrı durur ve hiçbir sayfa/hekim/tedavi alanına YAZILMAZ. "Uygula" yalnızca durum + audit
///   kaydeder; metin düzenleyicideki alana aktarılır ve sayfa ancak yöneticinin normal "Kaydet"iyle değişir.
/// - Yasak ifade denetimi (<see cref="ContentChecker"/>) AI çıktısına ve elle yazılan metne uygulanır; yalnızca uyarır.
/// </summary>
public sealed class ContentDraftService(IAppDbContext db, ClinicAccess access, IAiProvider ai, IAiQuota quota, IAuditLogger audit,
    IClock clock, ILogger<ContentDraftService> log)
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);
    private const int MaxCheckFields = 20, MaxCheckLength = 5000;

    public ContentAssistantInfo Info() => new(ai.IsEnabled);

    public async Task<ContentDraftDto> CreateAsync(CreateContentDraftRequest r, CancellationToken ct)
    {
        access.EnsureAdmin();
        if (!Enum.IsDefined(r.Target)) throw new ValidationAppException("content.invalidTarget");
        if (!Enum.IsDefined(r.Language)) throw new ValidationAppException("content.invalidLanguage");
        var notes = Validate.Optional(r.Notes, "notes", ContentAssistant.MaxNotesLength);
        if (!ai.IsEnabled) throw new ServiceUnavailableAppException("ai.disabled");

        var facts = await FactsAsync(r.Target, r.TargetId, r.Language, PersonalDataScrubber.Scrub(notes), ct);
        if (!quota.TryAcquire($"content:{access.ClinicId}"))
            throw new TooManyRequestsAppException("ai.quotaExceeded", 3600);

        var request = new AiRequest(ContentAssistant.Purpose, ContentAssistant.SystemPrompt(r.Target, r.Language),
            ContentAssistant.UserContent(r.Target, r.Language, facts), ContentAssistant.MaxOutputTokens(r.Target));
        string raw;
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(Timeout);
            raw = await ai.CompleteJsonAsync(request, cts.Token);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            log.LogWarning("AI content draft unavailable ({Provider}): {Error}", ai.Name, ex.GetType().Name);
            throw new ServiceUnavailableAppException("ai.unavailable");
        }
        var output = ContentAssistant.Parse(raw, r.Target);
        if (output is null)
        {
            log.LogWarning("AI content draft returned invalid output ({Provider}, {Target})", ai.Name, r.Target);
            throw new ServiceUnavailableAppException("ai.invalidOutput");
        }

        var draft = new AiContentDraft
        {
            ClinicId = access.ClinicId, Target = r.Target, TargetId = r.TargetId, Language = r.Language,
            Question = output.Question, Text = output.Text, Provider = ai.Name, CreatedByUserId = access.UserId,
        };
        db.AiContentDrafts.Add(draft);
        var findings = Findings(await DentistTitlesAsync(ct), output.Question, output.Text);
        // Metin audit'e yazılmaz; yalnızca ne üretildiği ve uyarı sayısı.
        audit.Add("ai.contentDraft.create", nameof(AiContentDraft), draft.Id.ToString(),
            new { target = r.Target.ToString(), r.TargetId, language = r.Language.ToString(), provider = ai.Name, warnings = findings.Count },
            access.ClinicId);
        await db.SaveChangesAsync(ct);
        return new ContentDraftDto(draft.Id, draft.Target, draft.TargetId, draft.Language, draft.Question, draft.Text, findings, draft.Provider);
    }

    /// <summary>"Uygula": taslak düzenleyiciye aktarıldı. Sayfaya YAZMAZ; yalnızca durum, düzenlendi mi ve audit.</summary>
    public async Task<ApplyContentDraftResult> ApplyAsync(Guid id, ApplyContentDraftRequest r, CancellationToken ct)
    {
        access.EnsureAdmin();
        var draft = await PendingAsync(id, ct);
        var max = ContentAssistant.MaxLength(draft.Target);
        var text = Validate.Required(r.Text, "text", max);
        var question = draft.Target == ContentTarget.Faq ? Validate.Required(r.Question, "question", ContentAssistant.MaxQuestionLength) : null;
        draft.Status = AiDraftStatus.Applied;
        draft.EditedBeforeApply = text != draft.Text.Trim() || (question is not null && question != draft.Question?.Trim());
        draft.ResolvedByUserId = access.UserId;
        draft.ResolvedAtUtc = clock.UtcNow;
        var findings = Findings(await DentistTitlesAsync(ct), question, text);
        audit.Add("ai.contentDraft.apply", nameof(AiContentDraft), draft.Id.ToString(),
            new { target = draft.Target.ToString(), draft.TargetId, edited = draft.EditedBeforeApply, warnings = findings.Count }, access.ClinicId);
        await db.SaveChangesAsync(ct);
        return new ApplyContentDraftResult(findings);
    }

    public async Task DiscardAsync(Guid id, CancellationToken ct)
    {
        access.EnsureAdmin();
        var draft = await PendingAsync(id, ct);
        draft.Status = AiDraftStatus.Discarded;
        draft.ResolvedByUserId = access.UserId;
        draft.ResolvedAtUtc = clock.UtcNow;
        audit.Add("ai.contentDraft.discard", nameof(AiContentDraft), draft.Id.ToString(), new { target = draft.Target.ToString() }, access.ClinicId);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Elle yazılan metin için canlı uyarı (yalnızca okur; hiçbir şeyi engellemez/kaydetmez).</summary>
    public async Task<ContentCheckResponse> CheckAsync(ContentCheckRequest r, CancellationToken ct)
    {
        _ = access.ClinicId;
        var texts = r.Texts ?? [];
        if (texts.Count > MaxCheckFields || texts.Values.Any(v => v?.Length > MaxCheckLength))
            throw new ValidationAppException("content.checkTooLarge");
        var titles = await DentistTitlesAsync(ct);
        return new ContentCheckResponse(texts.ToDictionary(kv => kv.Key, kv => Findings(titles, kv.Value)));
    }

    private static IReadOnlyList<ContentFinding> Findings(IReadOnlyList<(string? Title, string FullName)> dentists, params string?[] texts) =>
        [.. texts.SelectMany(t => ContentChecker.Find(t).Concat(ContentChecker.FindTitleMismatches(t, dentists)))];

    /// <summary>Unvan uyuşmazlığı denetimi için kliniğin hekimleri (tenant filtresiyle).</summary>
    private async Task<IReadOnlyList<(string? Title, string FullName)>> DentistTitlesAsync(CancellationToken ct) =>
        (await db.Dentists.AsNoTracking().Select(d => new { d.Title, d.FullName }).ToListAsync(ct)).Select(d => ((string?)d.Title, d.FullName)).ToList();

    private async Task<AiContentDraft> PendingAsync(Guid id, CancellationToken ct)
    {
        var draft = await db.AiContentDrafts.FirstOrDefaultAsync(d => d.Id == id, ct) ?? throw new NotFoundAppException("content.draftNotFound");
        if (draft.Status != AiDraftStatus.Pending) throw new ConflictAppException("content.draftResolved");
        return draft;
    }

    private static string? Pick(LocalizedText t, Language lang) =>
        (lang == Language.En ? t.En ?? t.Tr : t.Tr ?? t.En) is { Length: > 0 } v ? v : null;

    /// <summary>Yalnızca klinik + hekim bilgisi. Telefon/e-posta/adres satırı bile gönderilmez; konum = ilçe, il.</summary>
    private async Task<ContentFacts> FactsAsync(ContentTarget target, Guid? targetId, Language lang, string? notes, CancellationToken ct)
    {
        var clinic = await db.Clinics.AsNoTracking().Where(c => c.Id == access.ClinicId)
            .Select(c => new { c.Name, c.District, c.City }).FirstAsync(ct);
        var location = string.Join(", ", new[] { clinic.District, clinic.City }.Where(x => !string.IsNullOrWhiteSpace(x)));
        var treatments = (await db.TreatmentTypes.AsNoTracking().Where(t => t.IsActive).OrderBy(t => t.DisplayOrder)
            .Select(t => t.Name).ToListAsync(ct)).Select(n => Pick(n, lang)).OfType<string>().ToList();
        var dentistRows = await db.Dentists.AsNoTracking().Where(d => d.IsActive && d.IsVisibleOnPage).OrderBy(d => d.DisplayOrder)
            .Select(d => new { d.Title, d.FullName, d.Specialty }).ToListAsync(ct);
        var dentists = dentistRows.Select(d => Join(d.Title, d.FullName) + (Pick(d.Specialty, lang) is { } s ? $" ({s})" : "")).ToList();

        string? subject = null;
        var subjectFacts = new List<(string, string)>();
        switch (target)
        {
            case ContentTarget.TreatmentDescription:
            {
                var t = await db.TreatmentTypes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == targetId, ct)
                    ?? throw new NotFoundAppException("content.targetNotFound");
                subject = Pick(t.Name, lang);
                subjectFacts.Add(("durationMinutes", t.DurationMinutes.ToString()));
                break;
            }
            case ContentTarget.DentistBio:
            {
                var d = await db.Dentists.AsNoTracking().FirstOrDefaultAsync(x => x.Id == targetId, ct)
                    ?? throw new NotFoundAppException("content.targetNotFound");
                subject = Join(d.Title, d.FullName);
                if (Pick(d.Specialty, lang) is { } sp) subjectFacts.Add(("specialty", sp));
                if (Pick(d.Education, lang) is { } ed) subjectFacts.Add(("education", ed));
                if (d.ExperienceYears is { } y) subjectFacts.Add(("experienceYears", y.ToString()));
                break;
            }
            default:
                if (targetId is not null) throw new ValidationAppException("content.unexpectedTarget");
                break;
        }
        return new ContentFacts(clinic.Name, location.Length > 0 ? location : null, treatments, dentists, subject, subjectFacts, notes);
    }

    private static string Join(string? title, string name) => string.IsNullOrWhiteSpace(title) ? name : $"{title} {name}";
}
