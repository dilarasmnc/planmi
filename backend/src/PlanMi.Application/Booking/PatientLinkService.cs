using Microsoft.EntityFrameworkCore;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Common;
using PlanMi.Application.Consent;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;

namespace PlanMi.Application.Booking;

public sealed record UnsubscribeResult(string ClinicName, string? ClinicPhone);

/// <summary>Anket sayfasının başlığı için en az bilgi: klinik, hekim, randevu zamanı (tedavi/şikâyet yok).</summary>
public sealed record PatientSurveyDto(string ClinicName, string DentistName, DateTime AppointmentStartUtc, string TimeZoneId, Language Language);
public sealed record SubmitSurveyRequest(int? Score, string? Comment);
public sealed record SurveyThanksDto(string ClinicName);

/// <summary>
/// E-postadaki tek amaçlı hasta bağlantıları (giriş yok). Belirteç yalnızca hash'iyle aranır; amacı tutmayan, süresi dolmuş veya
/// iptal edilmiş belirteç ve askıdaki klinik 404 <c>link.invalid</c>. Belirteç adreste değil <c>X-Appointment-Token</c> başlığında gelir.
/// </summary>
public sealed class PatientLinkService(IAppDbContext db, IPublicClinicScope scope, ITenantContext tenant, IAuditLogger audit,
    IClock clock, ConsentTextService consentTexts)
{
    /// <summary>
    /// Kontrol hatırlatmalarını tek tıkla durdurur: hastanın en son tercihi "hayır" olur (yeni CheckupReminder satırı, Granted=false).
    /// Tekrar tıklamak güvenlidir (zaten kapalıysa yeni satır yazılmaz). Randevu bilgisi döndürmez.
    /// </summary>
    public async Task<UnsubscribeResult> UnsubscribeCheckupAsync(string token, CancellationToken ct)
    {
        var (t, c) = await EnterAsync(token, AccessTokenPurpose.Unsubscribe, ct);
        var patientId = await db.Appointments.Where(a => a.Id == t.AppointmentId).Select(a => a.PatientId).FirstAsync(ct);
        if (await CheckupConsent.HasAsync(db, c.Id, patientId, ct))
        {
            var (noticeId, _) = await consentTexts.CurrentIdsAsync(ct);
            db.ConsentRecords.Add(CheckupConsent.Record(c.Id, patientId, t.AppointmentId, ConsentChannel.Online, null, tenant.IpAddress,
                noticeId, granted: false));
            audit.Add("patient.checkupReminder.optOut", nameof(Patient), patientId.ToString());
            await db.SaveChangesAsync(ct);
        }
        return new UnsubscribeResult(c.Name, c.Phone);
    }

    // ------------------------------------------------------------------ memnuniyet anketi (4.2)

    /// <summary>
    /// Anket bağlantısı: geçersiz/başka amaçlı → 404 <c>link.invalid</c>; zaten yanıtlanmış → 409 <c>survey.alreadyAnswered</c>;
    /// süresi dolmuş (7 gün) → 404 <c>survey.expired</c>.
    /// </summary>
    public async Task<PatientSurveyDto> GetSurveyAsync(string token, CancellationToken ct)
    {
        var (t, c) = await EnterSurveyAsync(token, ct);
        var a = await db.Appointments.AsNoTracking().Where(x => x.Id == t.AppointmentId)
            .Select(x => new { x.StartUtc, Dentist = x.Dentist!.FullName, x.Patient!.PreferredLanguage }).FirstAsync(ct);
        return new PatientSurveyDto(c.Name, a.Dentist, a.StartUtc, c.TimeZoneId, a.PreferredLanguage);
    }

    /// <summary>
    /// Yanıt: 1–5 puan zorunlu, yorum isteğe bağlı (en fazla 500 karakter). Bağlantı tek kullanımlıktır: yanıtla birlikte iptal edilir;
    /// eşzamanlı ikinci gönderim benzersiz indeksle reddedilir. Yorum audit'e yazılmaz (sağlık bilgisi içerebilir).
    /// </summary>
    public async Task<SurveyThanksDto> SubmitSurveyAsync(string token, SubmitSurveyRequest r, CancellationToken ct)
    {
        if (r?.Score is not (>= 1 and <= 5) || r.Score is not { } score)
            throw new ValidationAppException("survey.scoreRequired", "score: survey.scoreRequired",
                new Dictionary<string, string[]> { ["score"] = ["survey.scoreRequired"] });
        var comment = Validate.Optional(r.Comment, "comment", SatisfactionSurveyRules.MaxCommentLength);
        var (t, c) = await EnterSurveyAsync(token, ct);
        var a = await db.Appointments.AsNoTracking().Where(x => x.Id == t.AppointmentId)
            .Select(x => new { x.Id, x.PatientId, x.DentistId, x.Status }).FirstAsync(ct);
        if (a.Status != AppointmentStatus.Completed) throw new NotFoundAppException("survey.expired");
        var survey = new SatisfactionSurvey { AppointmentId = a.Id, PatientId = a.PatientId, DentistId = a.DentistId, Score = score, Comment = comment };
        db.SatisfactionSurveys.Add(survey);
        var tracked = await db.AppointmentAccessTokens.FirstAsync(x => x.Id == t.Id, ct);
        tracked.RevokedAtUtc = clock.UtcNow;
        audit.Add("survey.respond", nameof(Appointment), a.Id.ToString(), new { score, hasComment = comment is not null });
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { throw new ConflictAppException("survey.alreadyAnswered"); }
        return new SurveyThanksDto(c.Name);
    }

    private async Task<(AppointmentAccessToken Token, Clinic Clinic)> EnterSurveyAsync(string token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 200) throw new NotFoundAppException("link.invalid");
        var hash = Security.Hash(token);
        var t = await db.AppointmentAccessTokens.IgnoreQueryFilters().AsNoTracking()
                    .FirstOrDefaultAsync(x => x.TokenHash == hash && x.Purpose == AccessTokenPurpose.Survey, ct)
                ?? throw new NotFoundAppException("link.invalid");
        var c = await db.Clinics.AsNoTracking().FirstOrDefaultAsync(x => x.Id == t.ClinicId && x.Status == ClinicStatus.Active, ct)
                ?? throw new NotFoundAppException("link.invalid");
        scope.Enter(c.Id);
        if (await db.SatisfactionSurveys.AnyAsync(s => s.AppointmentId == t.AppointmentId, ct)) throw new ConflictAppException("survey.alreadyAnswered");
        if (t.RevokedAtUtc is not null || t.ExpiresAtUtc <= clock.UtcNow) throw new NotFoundAppException("survey.expired");
        return (t, c);
    }

    private async Task<(AppointmentAccessToken Token, Clinic Clinic)> EnterAsync(string token, AccessTokenPurpose purpose, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 200) throw new NotFoundAppException("link.invalid");
        var hash = Security.Hash(token);
        var now = clock.UtcNow;
        var t = await db.AppointmentAccessTokens.IgnoreQueryFilters().AsNoTracking()
                    .FirstOrDefaultAsync(x => x.TokenHash == hash && x.Purpose == purpose && x.RevokedAtUtc == null && x.ExpiresAtUtc > now, ct)
                ?? throw new NotFoundAppException("link.invalid");
        var c = await db.Clinics.AsNoTracking().FirstOrDefaultAsync(x => x.Id == t.ClinicId && x.Status == ClinicStatus.Active, ct)
                ?? throw new NotFoundAppException("link.invalid");
        scope.Enter(c.Id);
        return (t, c);
    }
}
