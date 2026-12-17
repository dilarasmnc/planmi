using Microsoft.EntityFrameworkCore;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Clinics;
using PlanMi.Application.Common;
using PlanMi.Application.Scheduling;
using PlanMi.Domain.Common;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;

namespace PlanMi.Application.Appointments;

/// <summary>
/// Seri oluşturma: ya mevcut bir randevudan (<c>FromAppointmentId</c>; randevu 1. seans olur, hasta/tedavi/hekim
/// ondan alınır) ya da <c>PatientId + TreatmentTypeId + DentistId + FirstDate</c> ile (seanslar randevusuz planlanır).
/// Seans sayısı ve aralığı verilmezse tedavi türünün varsayılanları kullanılır.
/// </summary>
public sealed record CreateSeriesRequest(
    Guid? FromAppointmentId, Guid? PatientId, Guid? TreatmentTypeId, Guid? DentistId, DateOnly? FirstDate,
    int? SessionCount, int? IntervalDays);

public sealed record ReplanSessionRequest(DateOnly PlannedDate);

public sealed record SeriesSessionDto(Guid Id, int SessionNo, DateOnly PlannedDate, Guid? AppointmentId,
    DateTime? AppointmentStartUtc, AppointmentStatus? AppointmentStatus);

public sealed record SeriesDto(Guid Id, Guid PatientId, string PatientName, Guid TreatmentTypeId, LocalizedText TreatmentName,
    Guid DentistId, int IntervalDays, TreatmentSeriesStatus Status, bool IsCompleted, DateTime CreatedAtUtc,
    IReadOnlyList<SeriesSessionDto> Sessions);

/// <summary>Çok seanslı tedavi serileri. Yetki: yönetici/sekreter tümü; hekim yalnızca sorumlu olduğu seriler.</summary>
public sealed class TreatmentSeriesService(IAppDbContext db, ClinicAccess access, AvailabilityService availability,
    IClock clock, IAuditLogger audit)
{
    public const int MinSessions = 2, MaxSessions = 20, MaxIntervalDays = 365;

    public async Task<IReadOnlyList<SeriesDto>> ListAsync(Guid? patientId, bool includeCancelled, CancellationToken ct)
    {
        var q = await ScopedAsync(ct);
        if (patientId is { } pid) q = q.Where(s => s.PatientId == pid);
        if (!includeCancelled) q = q.Where(s => s.Status == TreatmentSeriesStatus.Active);
        var list = await Query(q).OrderByDescending(s => s.CreatedAtUtc).Take(200).ToListAsync(ct);
        return list.Select(ToDto).ToList();
    }

    public async Task<SeriesDto> GetAsync(Guid id, CancellationToken ct) =>
        ToDto(await Query(await ScopedAsync(ct)).FirstOrDefaultAsync(s => s.Id == id, ct)
              ?? throw new NotFoundAppException("series.notFound"));

    public async Task<SeriesDto> CreateAsync(CreateSeriesRequest r, CancellationToken ct)
    {
        Guid patientId, treatmentTypeId, dentistId;
        DateOnly firstDate;
        Appointment? first = null;
        var clinic = await availability.LoadClinicAsync(ct);
        var tz = AvailabilityService.TimeZoneFor(clinic);

        if (r.FromAppointmentId is { } aid)
        {
            first = await db.Appointments.Include(a => a.SeriesSession).FirstOrDefaultAsync(a => a.Id == aid, ct)
                    ?? throw new NotFoundAppException("appointment.notFound");
            if (first.SeriesSession is not null) throw new ConflictAppException("series.appointmentAlreadyInSeries");
            if (first.Status == AppointmentStatus.Cancelled) throw new ConflictAppException("appointment.notEditable");
            (patientId, treatmentTypeId, dentistId) = (first.PatientId, first.TreatmentTypeId, first.DentistId);
            firstDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(first.StartUtc, tz));
        }
        else
        {
            if (r.PatientId is not { } p || r.TreatmentTypeId is not { } t || r.DentistId is not { } d || r.FirstDate is not { } f)
                throw new ValidationAppException("validation.required");
            (patientId, treatmentTypeId, dentistId, firstDate) = (p, t, d, f);
            if (!await db.Patients.AnyAsync(x => x.Id == patientId && !x.IsAnonymized, ct)) throw new NotFoundAppException("patient.notFound");
            if (!await db.Dentists.AnyAsync(x => x.Id == dentistId, ct)) throw new NotFoundAppException("dentist.notFound");
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(clock.UtcNow, tz));
            if (firstDate < today) throw Bad("firstDate", "appointment.inPast");
        }
        await EnsureCanManageAsync(dentistId, ct);

        var tt = await db.TreatmentTypes.AsNoTracking().FirstOrDefaultAsync(x => x.Id == treatmentTypeId, ct)
                 ?? throw new NotFoundAppException("treatmentType.notFound");
        if (!tt.IsMultiSession) throw Bad("treatmentTypeId", "series.notMultiSession");
        var count = r.SessionCount ?? tt.DefaultSessionCount ?? MinSessions;
        var interval = r.IntervalDays ?? tt.DefaultSessionIntervalDays ?? 7;
        if (count is < MinSessions or > MaxSessions) throw Bad("sessionCount", "validation.range");
        if (interval is < 1 or > MaxIntervalDays) throw Bad("intervalDays", "validation.range");

        var series = new TreatmentSeries
        {
            PatientId = patientId, TreatmentTypeId = treatmentTypeId, DentistId = dentistId, IntervalDays = interval,
            CreatedByUserId = access.UserId,
        };
        for (var i = 0; i < count; i++)
            series.Sessions.Add(new TreatmentSeriesSession
            {
                SeriesId = series.Id, SessionNo = i + 1, PlannedDate = firstDate.AddDays(i * interval),
                AppointmentId = i == 0 ? first?.Id : null,
            });
        db.TreatmentSeries.Add(series);
        audit.Add("series.create", nameof(TreatmentSeries), series.Id.ToString(),
            new { series.DentistId, series.TreatmentTypeId, sessions = count, interval, fromAppointment = first?.Id });
        await db.SaveChangesAsync(ct);
        return await GetAsync(series.Id, ct);
    }

    /// <summary>Randevusu olmayan seansın planlanan gününü değiştirir.</summary>
    public async Task<SeriesDto> ReplanSessionAsync(Guid seriesId, int sessionNo, ReplanSessionRequest r, CancellationToken ct)
    {
        var s = await LoadForWriteAsync(seriesId, ct);
        var session = s.Sessions.FirstOrDefault(x => x.SessionNo == sessionNo) ?? throw new NotFoundAppException("series.sessionNotFound");
        if (session.AppointmentId is not null) throw new ConflictAppException("series.sessionAlreadyBooked");
        session.PlannedDate = r.PlannedDate;
        audit.Add("series.replan", nameof(TreatmentSeries), s.Id.ToString(), new { sessionNo, r.PlannedDate });
        await db.SaveChangesAsync(ct);
        return await GetAsync(seriesId, ct);
    }

    /// <summary>Seriyi iptal eder. Bağlı randevular kendiliğinden iptal edilmez (ayrı ayrı yönetilir).</summary>
    public async Task<SeriesDto> CancelAsync(Guid seriesId, CancellationToken ct)
    {
        var s = await LoadForWriteAsync(seriesId, ct);
        s.Status = TreatmentSeriesStatus.Cancelled;
        s.CancelledAtUtc = clock.UtcNow;
        audit.Add("series.cancel", nameof(TreatmentSeries), s.Id.ToString());
        await db.SaveChangesAsync(ct);
        return await GetAsync(seriesId, ct);
    }

    private async Task<TreatmentSeries> LoadForWriteAsync(Guid id, CancellationToken ct)
    {
        var s = await (await ScopedAsync(ct)).Include(x => x.Sessions).FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundAppException("series.notFound");
        if (s.Status != TreatmentSeriesStatus.Active) throw new ConflictAppException("series.cancelled");
        return s;
    }

    private async Task<IQueryable<TreatmentSeries>> ScopedAsync(CancellationToken ct)
    {
        IQueryable<TreatmentSeries> q = db.TreatmentSeries;
        if (access.IsFrontDesk) return q;
        if (access.IsDentist && await access.CurrentDentistIdAsync(ct) is { } own) return q.Where(s => s.DentistId == own);
        throw new ForbiddenAppException();
    }

    private async Task EnsureCanManageAsync(Guid dentistId, CancellationToken ct)
    {
        if (access.IsFrontDesk) return;
        if (access.IsDentist && await access.CurrentDentistIdAsync(ct) == dentistId) return;
        throw new ForbiddenAppException("appointment.notOwn");
    }

    private static IQueryable<TreatmentSeries> Query(IQueryable<TreatmentSeries> q) =>
        q.AsNoTracking().Include(s => s.Patient).Include(s => s.TreatmentType)
            .Include(s => s.Sessions).ThenInclude(x => x.Appointment);

    private static SeriesDto ToDto(TreatmentSeries s)
    {
        var sessions = s.Sessions.OrderBy(x => x.SessionNo).Select(x => new SeriesSessionDto(
            x.Id, x.SessionNo, x.PlannedDate, x.AppointmentId, x.Appointment?.StartUtc, x.Appointment?.Status)).ToList();
        var completed = sessions.All(x => x.AppointmentStatus == AppointmentStatus.Completed);
        return new SeriesDto(s.Id, s.PatientId, s.Patient!.FullName, s.TreatmentTypeId, Localized.Copy(s.TreatmentType!.Name),
            s.DentistId, s.IntervalDays, s.Status, completed, s.CreatedAtUtc, sessions);
    }

    private static ValidationAppException Bad(string field, string code) =>
        new(code, $"{field}: {code}", new Dictionary<string, string[]> { [field] = [code] });
}
