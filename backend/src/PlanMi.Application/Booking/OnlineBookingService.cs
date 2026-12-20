using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Ai;
using PlanMi.Application.Appointments;
using PlanMi.Application.Common;
using PlanMi.Application.Consent;
using PlanMi.Application.Emails;
using PlanMi.Application.Scheduling;
using PlanMi.Domain.Common;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;

namespace PlanMi.Application.Booking;

// ------------------------------------------------------------------ istek / yanıt modelleri

public sealed record BookingTreatmentDto(Guid Id, LocalizedText Name, LocalizedText Description, int DurationMinutes,
    bool IsMultiSession, IReadOnlyList<Guid> DentistIds);
public sealed record BookingDentistDto(Guid Id, string FullName, string? Title, string? PhotoUrl, LocalizedText Specialty);
public sealed record BookingConsentTextsDto(Guid InformationNoticeTextId, int InformationNoticeVersion,
    Guid ExplicitConsentTextId, int ExplicitConsentVersion);
public sealed record BookingOptionsDto(string Slug, string Name, string? Phone, string TimeZoneId, int MinLeadHours,
    int MaxDaysAhead, int ChangeDeadlineHours, DateTime EarliestStartUtc, DateTime LatestStartUtc,
    IReadOnlyList<BookingTreatmentDto> Treatments, IReadOnlyList<BookingDentistDto> Dentists, BookingConsentTextsDto ConsentTexts);

public sealed record BookingSlotDto(DateTime StartUtc, DateTime EndUtc, Guid DentistId);

public sealed record SendCodeRequest(string Email, Language? Language, string? Website);
public sealed record SendCodeResult(int ResendAfterSeconds, int ExpiresInSeconds);

public sealed record OnlinePatientInput(string FullName, string Phone, string Email, Language? Language);
/// <summary>
/// Hastanın gördüğü metin sürümleri ve onayları. Aydınlatma: zorunlu "okudum, bilgilendirildim" (rıza değil).
/// Açık rıza ve AI aktarımı isteğe bağlı; AI aktarımı açık rıza olmadan verilemez.
/// </summary>
public sealed record BookingConsentInput(Guid InformationNoticeTextId, bool InformationNoticeAcknowledged,
    Guid ExplicitConsentTextId, bool ExplicitConsent, bool AiTransfer);
public sealed record CreateOnlineAppointmentRequest(Guid TreatmentTypeId, Guid? DentistId, DateTimeOffset Start,
    OnlinePatientInput Patient, string Code, BookingConsentInput Consents, string? ComplaintText, string? Website);

/// <summary>Hastaya gösterilen randevu özeti. Şikâyet, not, ünite ve iç alanlar YOK.</summary>
public sealed record PatientAppointmentDto(string ClinicSlug, string ClinicName, string? ClinicPhone, string? ClinicAddress,
    string TimeZoneId, Guid TreatmentTypeId, LocalizedText Treatment, Guid DentistId, string DentistName,
    DateTime StartUtc, DateTime EndUtc, AppointmentStatus Status, bool CanChange, DateTime ChangeDeadlineUtc, Language Language);
/// <param name="EmergencySigns">Şikâyette acil belirti var (yerel anahtar kelime kontrolü): sonuç ekranında klinik telefonuyla uyarı.</param>
public sealed record OnlineAppointmentResult(PatientAppointmentDto Appointment, string ManageToken, bool EmergencySigns = false);

/// <summary>
/// Adım 1 şikâyet kontrolü. Şikâyet yalnızca açık rızayla gönderilebilir; AI'a yalnızca ayrı AI aktarım onayıyla gider.
/// Acil belirti kontrolü her durumda sunucuda (AI'dan bağımsız) yapılır.
/// </summary>
public sealed record ComplaintCheckRequest(string ComplaintText, Guid ExplicitConsentTextId, bool ExplicitConsent, bool AiTransfer, string? Website);
/// <summary>AI'dan gelen serbest metin YOK: yalnızca acil işareti, durum ve kliniğin listesindeki tedavi kimliği.</summary>
public sealed record ComplaintCheckResult(bool Emergency, AiSuggestionStatus AiStatus, Guid? SuggestedTreatmentTypeId);

public sealed record PatientCancelRequest(string? Reason);
public sealed record PatientRescheduleRequest(DateTimeOffset Start, Guid? DentistId);

/// <summary>
/// Hasta online randevu akışı (anonim, rate limit'li). Klinik adresteki slug'dan çözülür ve istek o kliniğe kapsamlanır
/// (<see cref="IPublicClinicScope"/>): tenant filtresi ve yazma koruması açık kalır, personel ile aynı slot motoru kullanılır.
/// Kurallar (CLAUDE.md → 3. aşama kararları): yalnızca müsait slotlar; en az X saat önce, en fazla Y gün sonra; e-posta
/// kodu doğrulanmadan randevu oluşmaz; hasta başına en fazla 3 gelecek online randevu; e-posta + ad ile hasta eşleştirme;
/// KVKK onayları tür başına ayrı kayıt.
/// </summary>
public sealed class OnlineBookingService(
    IAppDbContext db, IPublicClinicScope scope, ITenantContext tenant, AvailabilityService availability,
    AppointmentService appointments, IAuditLogger audit, IClock clock, INotificationSender sender,
    IOptions<AppOptions> app, ILogger<OnlineBookingService> log, TreatmentSuggester suggester, IAiQuota aiQuota)
{
    public const int CodeLength = 6, CodeValidMinutes = 10, MaxCodeAttempts = 5, ResendSeconds = 60, MaxCodesPerHour = 5;
    public const int MaxFutureOnlineAppointments = 3, MaxSlotDays = 14, MaxComplaintLength = 2000;

    // ------------------------------------------------------------------ seçenekler ve slotlar

    public async Task<BookingOptionsDto> GetOptionsAsync(string slug, CancellationToken ct)
    {
        var c = await EnterAsync(slug, ct);
        var dentists = await db.Dentists.AsNoTracking().Where(d => d.IsActive && d.IsBookableOnline)
            .OrderBy(d => d.DisplayOrder).ThenBy(d => d.FullName)
            .Select(d => new { d.Id, d.FullName, d.Title, d.PhotoUrl, d.Specialty, d.IsVisibleOnPage,
                Treatments = d.TreatmentTypes.Select(t => t.TreatmentTypeId).ToList() })
            .ToListAsync(ct);
        var treatments = await BookableTreatments().OrderBy(t => t.DisplayOrder).ThenBy(t => t.Name.Tr).ToListAsync(ct);
        var treatmentDtos = treatments
            .Select(t => new BookingTreatmentDto(t.Id, t.Name, t.Description, t.DurationMinutes, t.IsMultiSession,
                dentists.Where(d => d.Treatments.Contains(t.Id)).Select(d => d.Id).ToList()))
            .Where(t => t.DentistIds.Count > 0).ToList();
        var used = treatmentDtos.SelectMany(t => t.DentistIds).ToHashSet();
        // Tanıtım sayfasında gizli hekimin yalnızca adı gösterilir (fotoğraf/uzmanlık sayfa tercihine bağlı).
        var dentistDtos = dentists.Where(d => used.Contains(d.Id))
            .Select(d => new BookingDentistDto(d.Id, d.FullName, d.Title, d.IsVisibleOnPage ? d.PhotoUrl : null,
                d.IsVisibleOnPage ? d.Specialty : new LocalizedText())).ToList();
        var texts = await CurrentTextsAsync(c.Id, ct);
        var (earliest, latest) = Window(c);
        return new BookingOptionsDto(c.Slug, c.Name, c.Phone, c.TimeZoneId, c.OnlineBookingMinLeadHours, c.OnlineBookingMaxDaysAhead,
            c.PatientChangeDeadlineHours, earliest, latest, treatmentDtos, dentistDtos, texts);
    }

    public async Task<IReadOnlyList<BookingSlotDto>> GetSlotsAsync(string slug, Guid treatmentTypeId, Guid? dentistId,
        DateOnly from, int days, CancellationToken ct)
    {
        if (days is < 1 or > MaxSlotDays) throw Bad("days", "validation.range");
        var c = await EnterAsync(slug, ct);
        await RequireBookableTreatmentAsync(treatmentTypeId, ct);
        var slots = await FindSlotsAsync(c, treatmentTypeId, dentistId, from, days, null, ct);
        // "Fark etmez": aynı saat için yalnızca bir seçenek (en erken boş hekim; hekim sırası).
        return (dentistId is null ? slots.GroupBy(s => s.StartUtc).Select(g => g.First()) : slots)
            .Select(s => new BookingSlotDto(s.StartUtc, s.EndUtc, s.DentistId)).ToList();
    }

    // ------------------------------------------------------------------ şikâyet: acil kontrolü + AI tedavi önerisi

    public async Task<ComplaintCheckResult> CheckComplaintAsync(string slug, ComplaintCheckRequest r, CancellationToken ct)
    {
        var c = await EnterAsync(slug, ct);
        if (!string.IsNullOrEmpty(r.Website))
        {
            log.LogWarning("Booking honeypot triggered (complaint check) for clinic {ClinicId}", c.Id);
            throw new ValidationAppException("booking.rejected");
        }
        // Şikâyet sağlık verisidir: açık rıza olmadan sunucu da işlemez. AI aktarımı açık rıza olmadan verilemez.
        if (!r.ExplicitConsent) throw Bad("complaintText", "consent.complaintRequiresConsent");
        var complaint = Validate.Required(r.ComplaintText, "complaintText", MaxComplaintLength);
        var texts = await CurrentTextsAsync(c.Id, ct);
        if (r.ExplicitConsentTextId != texts.ExplicitConsentTextId) throw new ConflictAppException("consent.textChanged");

        var useAi = r.AiTransfer && aiQuota.TryAcquire(tenant.IpAddress);
        var candidates = useAi ? await SuggestionCandidatesAsync(ct) : [];
        var result = await suggester.SuggestAsync(complaint, candidates, useAi, ct);
        var status = r.AiTransfer && !useAi ? AiSuggestionStatus.Unavailable : result.Status;
        if (useAi)
        {
            // Yurt dışına aktarımın kanıtı (şikâyet metni yazılmaz): hangi açık rıza metni sürümüyle, ne zaman, sonuç.
            audit.Add("ai.treatmentSuggestion", nameof(ConsentText), texts.ExplicitConsentTextId.ToString(), new
            {
                explicitConsentVersion = texts.ExplicitConsentVersion, status = status.ToString(), result.Emergency,
            }, c.Id);
            await db.SaveChangesAsync(ct);
        }
        return new(result.Emergency, status, result.TreatmentTypeId);
    }

    /// <summary>AI'a sunulan seçenekler: options ile aynı küme (aktif, online, acil olmayan, en az bir online hekimi olan).</summary>
    private async Task<List<SuggestionCandidate>> SuggestionCandidatesAsync(CancellationToken ct) =>
        (await BookableTreatments()
            .Where(t => db.Dentists.Any(d => d.IsActive && d.IsBookableOnline && d.TreatmentTypes.Any(x => x.TreatmentTypeId == t.Id)))
            .OrderBy(t => t.DisplayOrder).ThenBy(t => t.Name.Tr)
            .Select(t => new { t.Id, t.Name }).ToListAsync(ct))
        .Select(t => new SuggestionCandidate(t.Id, t.Name.Tr ?? "", string.IsNullOrWhiteSpace(t.Name.En) ? t.Name.Tr ?? "" : t.Name.En)).ToList();

    // ------------------------------------------------------------------ e-posta kodu

    public async Task<SendCodeResult> SendCodeAsync(string slug, SendCodeRequest r, CancellationToken ct)
    {
        var c = await EnterAsync(slug, ct);
        var result = new SendCodeResult(ResendSeconds, CodeValidMinutes * 60);
        // Gizli alan doluysa bot: aynı yanıt verilir, e-posta gönderilmez (bota ipucu verilmez).
        if (!string.IsNullOrEmpty(r.Website))
        {
            log.LogWarning("Booking honeypot triggered (send code) for clinic {ClinicId}", c.Id);
            return result;
        }
        var email = Validate.Email(r.Email);
        var normalized = Security.NormalizeEmail(email);
        var now = clock.UtcNow;

        var last = await db.EmailVerificationCodes.AsNoTracking().Where(x => x.NormalizedEmail == normalized)
            .OrderByDescending(x => x.CreatedAtUtc).Select(x => (DateTime?)x.CreatedAtUtc).FirstOrDefaultAsync(ct);
        if (last is { } l && now < l.AddSeconds(ResendSeconds))
            throw new TooManyRequestsAppException("otp.resendTooSoon", (int)Math.Ceiling((l.AddSeconds(ResendSeconds) - now).TotalSeconds));
        // E-posta başına saatte en fazla 5 kod — tüm klinikler genelinde (e-posta kotası ve alıcıyı korur).
        var hourAgo = now.AddHours(-1);
        var recent = await db.EmailVerificationCodes.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.NormalizedEmail == normalized && x.CreatedAtUtc > hourAgo)
            .OrderBy(x => x.CreatedAtUtc).Select(x => x.CreatedAtUtc).ToListAsync(ct);
        if (recent.Count >= MaxCodesPerHour)
            throw new TooManyRequestsAppException("otp.tooManyCodes", (int)Math.Ceiling((recent[0].AddHours(1) - now).TotalSeconds));

        // Yalnızca en son kod geçerlidir: öncekiler hemen sona erer.
        var open = await db.EmailVerificationCodes.Where(x => x.NormalizedEmail == normalized && x.ConsumedAtUtc == null && x.ExpiresAtUtc > now)
            .ToListAsync(ct);
        foreach (var o in open) o.ExpiresAtUtc = now;

        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        var entry = new EmailVerificationCode { NormalizedEmail = normalized, ExpiresAtUtc = now.AddMinutes(CodeValidMinutes), IpAddress = tenant.IpAddress };
        entry.CodeHash = HashCode(entry.Id, code);
        db.EmailVerificationCodes.Add(entry);
        await db.SaveChangesAsync(ct);

        try
        {
            await sender.SendAsync(BookingEmails.VerificationCode(email, c.Name, code, r.Language ?? Language.Tr, CodeValidMinutes), ct);
        }
        catch (Exception ex)
        {
            log.LogError("Verification code email failed for clinic {ClinicId}: {Error}", c.Id, SafeLog.Describe(ex));
            entry.ExpiresAtUtc = now; // gönderilemeyen kod kullanılamaz; hasta yeniden isteyebilir
            await db.SaveChangesAsync(CancellationToken.None);
            throw new ServiceUnavailableAppException("email.sendFailed");
        }
        return result;
    }

    // ------------------------------------------------------------------ randevu oluşturma

    public async Task<OnlineAppointmentResult> CreateAsync(string slug, CreateOnlineAppointmentRequest r, CancellationToken ct)
    {
        var c = await EnterAsync(slug, ct);
        if (!string.IsNullOrEmpty(r.Website))
        {
            log.LogWarning("Booking honeypot triggered (create) for clinic {ClinicId}", c.Id);
            throw new ValidationAppException("booking.rejected");
        }
        var p = r.Patient ?? throw Bad("patient", "validation.required");
        var name = Validate.Required(p.FullName, "patient.fullName", 200);
        var phone = Validate.Phone(p.Phone, "patient.phone");
        var email = Validate.Email(p.Email, "patient.email");
        var language = p.Language ?? Language.Tr;
        var normalizedEmail = Security.NormalizeEmail(email);

        // KVKK: aydınlatma zorunlu; şikâyet ve AI aktarımı yalnızca açık rızayla.
        var consents = r.Consents ?? throw Bad("consents", "validation.required");
        if (!consents.InformationNoticeAcknowledged) throw Bad("consents.informationNoticeAcknowledged", "consent.noticeRequired");
        var complaint = Validate.Optional(r.ComplaintText, "complaintText", MaxComplaintLength);
        if (complaint is not null && !consents.ExplicitConsent) throw Bad("complaintText", "consent.complaintRequiresConsent");
        if (consents.AiTransfer && !consents.ExplicitConsent) throw Bad("consents.aiTransfer", "consent.aiRequiresExplicitConsent");
        var texts = await CurrentTextsAsync(c.Id, ct);
        // Hasta formu açıkken klinik yeni metin yayınladıysa: hasta yeni metni görmeden onay kaydedilmez.
        if (consents.InformationNoticeTextId != texts.InformationNoticeTextId || consents.ExplicitConsentTextId != texts.ExplicitConsentTextId)
            throw new ConflictAppException("consent.textChanged");

        var start = r.Start.UtcDateTime;
        EnsureInWindow(c, start, "start");
        var treatment = await RequireBookableTreatmentAsync(r.TreatmentTypeId, ct);

        // Kod randevudan önce doğrulanır (yanlış deneme ayrı kaydedilir); kod yalnızca randevu oluşunca tüketilir.
        var codeId = await VerifyCodeAsync(normalizedEmail, r.Code, ct);

        string rawToken = "";
        var id = await db.InBookingTransactionAsync(c.Id, async tc =>
        {
            var patient = await FindOrCreatePatientAsync(normalizedEmail, email, name, phone, language, tc);
            var future = await db.Appointments.CountAsync(a => a.PatientId == patient.Id && a.Source == AppointmentSource.Online
                && a.StartUtc > clock.UtcNow && (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Confirmed), tc);
            if (future >= MaxFutureOnlineAppointments) throw new ConflictAppException("booking.limitReached");

            var slot = await FindExactSlotAsync(c, treatment.Id, r.DentistId, start, null, tc)
                       ?? throw new ConflictAppException("booking.slotUnavailable");
            var a = new Appointment
            {
                PatientId = patient.Id, DentistId = slot.DentistId, UnitId = slot.UnitId, TreatmentTypeId = treatment.Id,
                StartUtc = slot.StartUtc, EndUtc = slot.EndUtc, Source = AppointmentSource.Online,
                Status = c.OnlineBookingAutoConfirm ? AppointmentStatus.Confirmed : AppointmentStatus.Pending,
                ComplaintText = complaint,
            };
            db.Appointments.Add(a);
            db.AppointmentStatusHistory.Add(new AppointmentStatusHistory
            {
                AppointmentId = a.Id, Change = AppointmentChange.Created, ToStatus = a.Status, NewStartUtc = a.StartUtc, NewDentistId = a.DentistId,
            });
            db.ConsentRecords.AddRange(ConsentTextService.Records(c.Id, patient.Id, a.Id, ConsentChannel.Online, null, tenant.IpAddress,
                texts.InformationNoticeTextId, texts.ExplicitConsentTextId, consents.ExplicitConsent, consents.AiTransfer));

            var code = await db.EmailVerificationCodes.FirstAsync(x => x.Id == codeId, tc);
            if (code.ConsumedAtUtc is not null) throw Bad("code", "otp.expired"); // aynı kodla eşzamanlı ikinci istek
            code.ConsumedAtUtc = clock.UtcNow;

            rawToken = Security.NewToken();
            db.AppointmentAccessTokens.Add(new AppointmentAccessToken
            {
                AppointmentId = a.Id, Purpose = AccessTokenPurpose.Manage, TokenHash = Security.Hash(rawToken), ExpiresAtUtc = a.EndUtc,
            });
            // Şikâyet metni audit'e yazılmaz (sağlık verisi); yalnızca var olup olmadığı.
            audit.Add("appointment.online.create", nameof(Appointment), a.Id.ToString(), new
            {
                a.DentistId, a.StartUtc, a.EndUtc, status = a.Status.ToString(), hasComplaint = complaint is not null,
                explicitConsent = consents.ExplicitConsent, aiTransfer = consents.AiTransfer,
            });
            await db.SaveChangesAsync(tc);
            return a.Id;
        }, ct);

        var dto = await ToPatientDtoAsync(id, c, ct);
        await TrySendAsync(BookingEmails.Booked(email, name, dto, ManageLink(rawToken)), "booked", id, ct);
        return new OnlineAppointmentResult(dto, rawToken, complaint is not null && EmergencyDetector.IsEmergency(complaint));
    }

    // ------------------------------------------------------------------ yönetim bağlantısı (e-postadaki link)

    public async Task<PatientAppointmentDto> GetManagedAsync(string token, CancellationToken ct)
    {
        var (t, c) = await EnterByTokenAsync(token, ct);
        return await ToPatientDtoAsync(t.AppointmentId, c, ct);
    }

    public async Task<IReadOnlyList<BookingSlotDto>> GetManagedSlotsAsync(string token, Guid? dentistId, DateOnly from, int days, CancellationToken ct)
    {
        if (days is < 1 or > MaxSlotDays) throw Bad("days", "validation.range");
        var (t, c) = await EnterByTokenAsync(token, ct);
        var a = await db.Appointments.AsNoTracking().FirstAsync(x => x.Id == t.AppointmentId, ct);
        var slots = await FindSlotsAsync(c, a.TreatmentTypeId, dentistId, from, days, a.Id, ct);
        return (dentistId is null ? slots.GroupBy(s => s.StartUtc).Select(g => g.First()) : slots)
            .Select(s => new BookingSlotDto(s.StartUtc, s.EndUtc, s.DentistId)).ToList();
    }

    public async Task<PatientAppointmentDto> CancelManagedAsync(string token, PatientCancelRequest r, CancellationToken ct)
    {
        var reason = Validate.Optional(r?.Reason, "reason", 500);
        var (t, c) = await EnterByTokenAsync(token, ct);
        await db.InBookingTransactionAsync(c.Id, async tc =>
        {
            var a = await db.Appointments.FirstAsync(x => x.Id == t.AppointmentId, tc);
            EnsureChangeable(c, a);
            await appointments.CancelTrackedAsync(a, reason is null ? "patient.cancelled" : $"patient.cancelled: {reason}", tc);
            audit.Add("appointment.online.cancel", nameof(Appointment), a.Id.ToString());
            await db.SaveChangesAsync(tc);
            return a.Id;
        }, ct);
        var dto = await ToPatientDtoAsync(t.AppointmentId, c, ct);
        if (await PatientContactAsync(t.AppointmentId, ct) is { } to)
            await TrySendAsync(BookingEmails.Cancelled(to.Email, to.Name, dto), "cancelled", t.AppointmentId, ct);
        return dto;
    }

    public async Task<PatientAppointmentDto> RescheduleManagedAsync(string token, PatientRescheduleRequest r, CancellationToken ct)
    {
        var (t, c) = await EnterByTokenAsync(token, ct);
        var start = r.Start.UtcDateTime;
        EnsureInWindow(c, start, "start");
        await db.InBookingTransactionAsync(c.Id, async tc =>
        {
            var a = await db.Appointments.FirstAsync(x => x.Id == t.AppointmentId, tc);
            EnsureChangeable(c, a);
            await RequireBookableTreatmentAsync(a.TreatmentTypeId, tc);
            var slot = await FindExactSlotAsync(c, a.TreatmentTypeId, r.DentistId, start, a.Id, tc)
                       ?? throw new ConflictAppException("booking.slotUnavailable");
            var (oldStart, oldDentist, from) = (a.StartUtc, a.DentistId, a.Status);
            a.StartUtc = slot.StartUtc;
            a.EndUtc = slot.EndUtc;
            a.DentistId = slot.DentistId;
            a.UnitId = slot.UnitId;
            // Onay gerektiren klinikte taşınan randevu yeniden onaya düşer.
            a.Status = c.OnlineBookingAutoConfirm ? AppointmentStatus.Confirmed : AppointmentStatus.Pending;
            a.UpdatedAtUtc = clock.UtcNow;
            a.Version = Guid.NewGuid();
            db.AppointmentStatusHistory.Add(new AppointmentStatusHistory
            {
                AppointmentId = a.Id, Change = AppointmentChange.Rescheduled, FromStatus = from, ToStatus = a.Status,
                OldStartUtc = oldStart, NewStartUtc = a.StartUtc, OldDentistId = oldDentist, NewDentistId = a.DentistId,
                Reason = "patient.rescheduled",
            });
            var tracked = await db.AppointmentAccessTokens.FirstAsync(x => x.Id == t.Id, tc);
            tracked.ExpiresAtUtc = a.EndUtc;
            audit.Add("appointment.online.reschedule", nameof(Appointment), a.Id.ToString(), new { oldStart, a.StartUtc, oldDentist, a.DentistId });
            await db.SaveChangesAsync(tc);
            return a.Id;
        }, ct);
        var dto = await ToPatientDtoAsync(t.AppointmentId, c, ct);
        if (await PatientContactAsync(t.AppointmentId, ct) is { } to)
            await TrySendAsync(BookingEmails.Rescheduled(to.Email, to.Name, dto, ManageLink(token)), "rescheduled", t.AppointmentId, ct);
        return dto;
    }

    // ------------------------------------------------------------------ yardımcılar

    /// <summary>Yalnızca aktif klinik ve yayındaki tanıtım sayfası; aksi 404 (tanıtım sayfasıyla aynı kural).</summary>
    private async Task<Clinic> EnterAsync(string slug, CancellationToken ct)
    {
        var s = (slug ?? "").Trim().ToLowerInvariant();
        var c = await db.Clinics.AsNoTracking().FirstOrDefaultAsync(x => x.Slug == s && x.Status == ClinicStatus.Active, ct)
                ?? throw new NotFoundAppException("page.notFound");
        if (!await db.ClinicPages.IgnoreQueryFilters().AnyAsync(x => x.ClinicId == c.Id && x.IsPublished, ct))
            throw new NotFoundAppException("page.notFound");
        scope.Enter(c.Id);
        return c;
    }

    /// <summary>
    /// Bağlantı belirteci: yalnızca hash'i aranır, süresi dolmuş/iptal edilmiş/başka amaçlı belirteç 404. Klinik askıdaysa da 404.
    /// Tanıtım sayfası yayından kalksa bile hasta mevcut randevusunu yönetebilir.
    /// </summary>
    private async Task<(AppointmentAccessToken Token, Clinic Clinic)> EnterByTokenAsync(string token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 200) throw new NotFoundAppException("booking.linkInvalid");
        var hash = Security.Hash(token);
        var now = clock.UtcNow;
        var t = await db.AppointmentAccessTokens.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(x => x.TokenHash == hash && x.Purpose == AccessTokenPurpose.Manage && x.RevokedAtUtc == null && x.ExpiresAtUtc > now, ct)
            ?? throw new NotFoundAppException("booking.linkInvalid");
        var c = await db.Clinics.AsNoTracking().FirstOrDefaultAsync(x => x.Id == t.ClinicId && x.Status == ClinicStatus.Active, ct)
                ?? throw new NotFoundAppException("booking.linkInvalid");
        scope.Enter(c.Id);
        return (t, c);
    }

    private IQueryable<TreatmentType> BookableTreatments() =>
        db.TreatmentTypes.AsNoTracking().Where(t => t.IsActive && t.IsOnlineBookable && !t.IsEmergencyType);

    private async Task<TreatmentType> RequireBookableTreatmentAsync(Guid id, CancellationToken ct) =>
        await BookableTreatments().FirstOrDefaultAsync(t => t.Id == id, ct) ?? throw new NotFoundAppException("treatmentType.notFound");

    private async Task<BookingConsentTextsDto> CurrentTextsAsync(Guid clinicId, CancellationToken ct)
    {
        var all = await db.ConsentTexts.AsNoTracking().Where(x => x.ClinicId == clinicId)
            .Select(x => new { x.Id, x.Kind, x.Version }).ToListAsync(ct);
        var notice = all.Where(x => x.Kind == ConsentTextKind.InformationNotice).MaxBy(x => x.Version)
                     ?? throw new InvalidOperationException("No information notice");
        var consent = all.Where(x => x.Kind == ConsentTextKind.ExplicitConsent).MaxBy(x => x.Version)
                      ?? throw new InvalidOperationException("No explicit consent text");
        return new(notice.Id, notice.Version, consent.Id, consent.Version);
    }

    private (DateTime Earliest, DateTime Latest) Window(Clinic c)
    {
        var now = clock.UtcNow;
        return (now.AddHours(c.OnlineBookingMinLeadHours), now.AddDays(c.OnlineBookingMaxDaysAhead));
    }

    private void EnsureInWindow(Clinic c, DateTime start, string field)
    {
        var (earliest, latest) = Window(c);
        if (start < earliest) throw Bad(field, "booking.tooSoon");
        if (start > latest) throw Bad(field, "booking.tooFar");
    }

    /// <summary>Hasta yalnızca mesai içindeki müsait slotları görür (acil blokları ve mesai dışı yok); pencere klinik ayarından.</summary>
    private async Task<List<Slot>> FindSlotsAsync(Clinic c, Guid treatmentTypeId, Guid? dentistId, DateOnly from, int days,
        Guid? excludeAppointmentId, CancellationToken ct)
    {
        var el = await availability.EligibilityAsync(treatmentTypeId, dentistId, onlineOnly: true, ct);
        if (el.DentistIds.Count == 0) return [];
        var tz = AvailabilityService.TimeZoneFor(c);
        var (earliest, latest) = Window(c);
        var fromUtc = SlotEngine.LocalToUtc(from, TimeOnly.MinValue, tz);
        var toUtc = SlotEngine.LocalToUtc(from.AddDays(days), TimeOnly.MinValue, tz);
        if (toUtc <= earliest || fromUtc > latest) return [];
        var data = await availability.LoadAsync(fromUtc, toUtc, el.DentistIds, null, excludeAppointmentId, ct);
        var result = new List<Slot>();
        for (var i = 0; i < days; i++)
        {
            var q = new SlotQuery(from.AddDays(i), tz, el.Treatment.DurationMinutes, c.SlotStepMinutes, earliest, Emergency: false, el.AllowedUnitIds);
            result.AddRange(SlotEngine.FindSlots(q, data.Dentists, data.Units).Where(s => s.StartUtc <= latest));
        }
        return result.OrderBy(s => s.StartUtc).ToList();
    }

    /// <summary>İstenen başlangıç, o günün müsait slotlarından biri olmalı (ızgarada, mesai içinde, boş). Hekim verilmezse ilk boş hekim.</summary>
    private async Task<Slot?> FindExactSlotAsync(Clinic c, Guid treatmentTypeId, Guid? dentistId, DateTime start, Guid? excludeId, CancellationToken ct)
    {
        var tz = AvailabilityService.TimeZoneFor(c);
        var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(start, tz));
        var slots = await FindSlotsAsync(c, treatmentTypeId, dentistId, day, 1, excludeId, ct);
        return slots.FirstOrDefault(s => s.StartUtc == start);
    }

    /// <summary>
    /// Kodu doğrular. Yanlış deneme hemen kaydedilir (randevu işleminden bağımsız). 5 yanlıştan sonra kod kullanılamaz.
    /// Dönüş: doğrulanan kodun kimliği (randevu oluşunca tüketilir).
    /// </summary>
    private async Task<Guid> VerifyCodeAsync(string normalizedEmail, string? code, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var entry = await db.EmailVerificationCodes.Where(x => x.NormalizedEmail == normalizedEmail && x.ConsumedAtUtc == null)
            .OrderByDescending(x => x.CreatedAtUtc).FirstOrDefaultAsync(ct);
        if (entry is null || entry.ExpiresAtUtc <= now) throw Bad("code", "otp.expired");
        if (entry.FailedAttempts >= MaxCodeAttempts) throw Bad("code", "otp.tooManyAttempts");
        var given = (code ?? "").Trim();
        var ok = given.Length == CodeLength && given.All(char.IsAsciiDigit)
                 && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(HashCode(entry.Id, given)), Encoding.ASCII.GetBytes(entry.CodeHash));
        if (ok) return entry.Id;
        entry.FailedAttempts++;
        await db.SaveChangesAsync(ct);
        var left = MaxCodeAttempts - entry.FailedAttempts;
        throw new ValidationAppException(left > 0 ? "otp.invalid" : "otp.tooManyAttempts", "Invalid code",
            new Dictionary<string, string[]> { ["code"] = [left > 0 ? "otp.invalid" : "otp.tooManyAttempts"] })
        { Extensions = new() { ["attemptsLeft"] = left } };
    }

    private static string HashCode(Guid id, string code) => Security.Hash($"{id:N}:{code}");

    /// <summary>
    /// Aynı klinikte e-posta + ad (normalize) eşleşirse mevcut hasta; aksi halde yeni hasta. E-posta kodla doğrulandığı için
    /// eşleşen kayıtta telefon ve dil güncellenir (eski değerler audit'te). Anonimleştirilmiş kayıtlar eşleşmez.
    /// </summary>
    private async Task<Patient> FindOrCreatePatientAsync(string normalizedEmail, string email, string name, string phone,
        Language language, CancellationToken ct)
    {
        var candidates = await db.Patients.Where(x => x.NormalizedEmail == normalizedEmail && !x.IsAnonymized)
            .OrderBy(x => x.CreatedAtUtc).ToListAsync(ct);
        var match = candidates.FirstOrDefault(x => PatientMatching.SameName(x.FullName, name));
        if (match is not null)
        {
            // Değişen iletişim/dil bilgisinin eski değeri audit'e yazılır (onaylı).
            var phoneChanged = match.Phone != phone;
            var languageChanged = match.PreferredLanguage != language;
            if (phoneChanged || languageChanged)
                audit.Add("patient.online.update", nameof(Patient), match.Id.ToString(), new
                {
                    oldPhone = phoneChanged ? match.Phone : null,
                    oldLanguage = languageChanged ? match.PreferredLanguage.ToString() : null,
                });
            match.Phone = phone;
            match.PreferredLanguage = language;
            return match;
        }
        var p = new Patient { FullName = name, Phone = phone, Email = email, NormalizedEmail = normalizedEmail, PreferredLanguage = language };
        db.Patients.Add(p);
        return p;
    }

    private void EnsureChangeable(Clinic c, Appointment a)
    {
        if (a.Status is not (AppointmentStatus.Pending or AppointmentStatus.Confirmed)) throw new ConflictAppException("booking.notChangeable");
        if (clock.UtcNow > a.StartUtc.AddHours(-c.PatientChangeDeadlineHours)) throw new ConflictAppException("booking.changeDeadlinePassed");
    }

    private async Task<PatientAppointmentDto> ToPatientDtoAsync(Guid appointmentId, Clinic c, CancellationToken ct)
    {
        var a = await db.Appointments.AsNoTracking().Where(x => x.Id == appointmentId)
            .Select(x => new { x.TreatmentTypeId, Treatment = x.TreatmentType!.Name, x.DentistId, Dentist = x.Dentist!.FullName, DentistTitle = x.Dentist.Title,
                x.StartUtc, x.EndUtc, x.Status, x.Patient!.PreferredLanguage })
            .FirstAsync(ct);
        var deadline = a.StartUtc.AddHours(-c.PatientChangeDeadlineHours);
        var canChange = (a.Status is AppointmentStatus.Pending or AppointmentStatus.Confirmed) && clock.UtcNow <= deadline;
        var address = string.Join(", ", new[] { c.Address, string.Join(" / ", new[] { c.District, c.City }.Where(x => !string.IsNullOrWhiteSpace(x))) }
            .Where(x => !string.IsNullOrWhiteSpace(x)));
        return new PatientAppointmentDto(c.Slug, c.Name, c.Phone, string.IsNullOrEmpty(address) ? null : address, c.TimeZoneId,
            a.TreatmentTypeId, a.Treatment, a.DentistId, string.IsNullOrWhiteSpace(a.DentistTitle) ? a.Dentist : $"{a.DentistTitle} {a.Dentist}",
            a.StartUtc, a.EndUtc, a.Status, canChange, deadline, a.PreferredLanguage);
    }

    private async Task<(string Email, string Name)?> PatientContactAsync(Guid appointmentId, CancellationToken ct)
    {
        var p = await db.Appointments.AsNoTracking().Where(x => x.Id == appointmentId)
            .Select(x => new { x.Patient!.Email, x.Patient.FullName }).FirstAsync(ct);
        return p.Email is null ? null : (p.Email, p.FullName);
    }

    // Belirteç adresin parça (#) kısmında: tarayıcı bunu sunucuya hiç göndermez (barındırma/proxy erişim loglarına ve Referer'a girmez).
    private string ManageLink(string token) => $"{app.Value.PublicWebUrl.TrimEnd('/')}/randevu#t={Uri.EscapeDataString(token)}";

    /// <summary>
    /// Onay/değişiklik/iptal e-postası işlemden sonra hemen gider (CLAUDE.md). Gönderilemezse randevu geçerli kalır, hata loglanır;
    /// 4. aşamada bildirim tablosu üzerinden yeniden denenecek.
    /// </summary>
    private async Task TrySendAsync(OutgoingMessage message, string kind, Guid appointmentId, CancellationToken ct)
    {
        try { await sender.SendAsync(message, ct); }
        catch (Exception ex) { log.LogError("Booking email ({Kind}) failed for appointment {AppointmentId}: {Error}", kind, appointmentId, SafeLog.Describe(ex)); }
    }

    private static ValidationAppException Bad(string field, string code) =>
        new(code, $"{field}: {code}", new Dictionary<string, string[]> { [field] = [code] });
}
