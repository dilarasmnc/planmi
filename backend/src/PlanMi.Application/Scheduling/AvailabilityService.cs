using Microsoft.EntityFrameworkCore;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Clinics;
using PlanMi.Application.Common;
using PlanMi.Domain.Entities;

namespace PlanMi.Application.Scheduling;

public sealed record AvailabilityRequest(Guid TreatmentTypeId, DateOnly From, int Days = 1, Guid? DentistId = null, bool Emergency = false);
public sealed record SlotDto(DateTime StartUtc, DateTime EndUtc, Guid DentistId, Guid UnitId, bool InReservedBlock);

/// <summary>Bir randevu türü için seçilebilecek hekimler ve üniteler.</summary>
internal sealed record Eligibility(TreatmentType Treatment, List<Guid> DentistIds, HashSet<Guid> AllowedUnitIds);

/// <summary>
/// Veritabanından müsaitlik girdilerini toplar ve <see cref="SlotEngine"/>'e verir.
/// Hem müsaitlik listesinde hem randevu kaydederken aynı yükleyici kullanılır → iki yol aynı kurala bakar.
/// </summary>
public sealed class AvailabilityService(IAppDbContext db, ClinicAccess access, IClock clock)
{
    public const int MaxDays = 14;

    /// <summary>Personel için müsait slotlar (mesai içi). Hasta akışı 3. aşamada aynı motoru online filtrelerle kullanır.</summary>
    public async Task<IReadOnlyList<SlotDto>> GetSlotsAsync(AvailabilityRequest r, CancellationToken ct)
    {
        if (r.Days is < 1 or > MaxDays) throw new ValidationAppException("validation.range");
        var clinic = await LoadClinicAsync(ct);
        var tz = TimeZoneFor(clinic);
        var el = await EligibilityAsync(r.TreatmentTypeId, r.DentistId, onlineOnly: false, ct);
        if (el.DentistIds.Count == 0) return [];

        var duration = el.Treatment.DurationMinutes;
        var fromUtc = SlotEngine.LocalToUtc(r.From, TimeOnly.MinValue, tz);
        var toUtc = SlotEngine.LocalToUtc(r.From.AddDays(r.Days), TimeOnly.MinValue, tz);
        var data = await LoadAsync(fromUtc, toUtc, el.DentistIds, null, null, ct);

        var result = new List<SlotDto>();
        for (var i = 0; i < r.Days; i++)
        {
            var q = new SlotQuery(r.From.AddDays(i), tz, duration, clinic.SlotStepMinutes, clock.UtcNow, r.Emergency, el.AllowedUnitIds);
            result.AddRange(SlotEngine.FindSlots(q, data.Dentists, data.Units)
                .Select(s => new SlotDto(s.StartUtc, s.EndUtc, s.DentistId, s.UnitId, s.InReservedBlock)));
        }
        return result;
    }

    internal async Task<Clinic> LoadClinicAsync(CancellationToken ct) =>
        await db.Clinics.AsNoTracking().FirstOrDefaultAsync(c => c.Id == access.ClinicId, ct)
        ?? throw new NotFoundAppException("clinic.notFound");

    internal static TimeZoneInfo TimeZoneFor(Clinic c) => TimeZoneInfo.FindSystemTimeZoneById(c.TimeZoneId);

    /// <summary>
    /// Tedavi türünü yapabilen aktif hekimler ve izinli aktif üniteler.
    /// Hekim yalnızca listesindeki tedavileri yapar (boş liste = hiçbir randevu atanamaz).
    /// Tedavinin ünite listesi boşsa tüm üniteler uygundur.
    /// </summary>
    internal async Task<Eligibility> EligibilityAsync(Guid treatmentTypeId, Guid? dentistId, bool onlineOnly, CancellationToken ct)
    {
        var tt = await db.TreatmentTypes.AsNoTracking().Include(t => t.AllowedUnits)
                     .FirstOrDefaultAsync(t => t.Id == treatmentTypeId && t.IsActive, ct)
                 ?? throw new NotFoundAppException("treatmentType.notFound");

        var dq = db.Dentists.AsNoTracking().Where(d => d.IsActive
            && d.TreatmentTypes.Any(x => x.TreatmentTypeId == treatmentTypeId));
        if (onlineOnly) dq = dq.Where(d => d.IsBookableOnline);
        if (dentistId is { } did) dq = dq.Where(d => d.Id == did);
        var dentistIds = await dq.Select(d => d.Id).ToListAsync(ct);

        var allowed = tt.AllowedUnits.Select(u => u.UnitId).ToList();
        var unitIds = await db.Units.AsNoTracking()
            .Where(u => u.IsActive && (allowed.Count == 0 || allowed.Contains(u.Id)))
            .Select(u => u.Id).ToListAsync(ct);
        return new Eligibility(tt, dentistIds, unitIds.ToHashSet());
    }

    internal sealed record Inputs(List<DentistInput> Dentists, List<UnitInput> Units);

    /// <summary>
    /// [fromUtc, toUtc) penceresi için hekim ve ünite girdileri. Pencere bir gün genişletilir ki gün sınırına
    /// taşan randevu/izin kayıtları da görülsün. <paramref name="unitIds"/> null ise tüm aktif üniteler.
    /// <paramref name="excludeAppointmentId"/>: taşınan randevunun kendisi meşgul sayılmaz.
    /// </summary>
    internal async Task<Inputs> LoadAsync(DateTime fromUtc, DateTime toUtc, IReadOnlyCollection<Guid> dentistIds,
        IReadOnlyCollection<Guid>? unitIds, Guid? excludeAppointmentId, CancellationToken ct)
    {
        var from = fromUtc.AddDays(-1);
        var to = toUtc.AddDays(1);

        var dentists = await db.Dentists.AsNoTracking().Where(d => dentistIds.Contains(d.Id))
            .Select(d => new { d.Id, d.DisplayOrder }).ToListAsync(ct);
        var working = await db.WorkingHours.AsNoTracking().Where(w => dentistIds.Contains(w.DentistId)).ToListAsync(ct);
        var breaks = await db.BreakTimes.AsNoTracking().Where(b => dentistIds.Contains(b.DentistId)).ToListAsync(ct);
        var timeOffs = await db.TimeOffs.AsNoTracking()
            .Where(t => t.StartUtc < to && t.EndUtc > from && (t.DentistId == null || dentistIds.Contains(t.DentistId.Value)))
            .ToListAsync(ct);

        var unitQuery = db.Units.AsNoTracking().Where(u => u.IsActive);
        if (unitIds is not null) unitQuery = unitQuery.Where(u => unitIds.Contains(u.Id));
        var units = await unitQuery.Select(u => new { u.Id, u.DisplayOrder }).ToListAsync(ct);
        var unitIdList = units.Select(u => u.Id).ToList();

        var reserved = await db.ReservedBlocks.AsNoTracking()
            .Where(b => b.StartUtc < to && b.EndUtc > from
                        && (dentistIds.Contains(b.DentistId) || (b.UnitId != null && unitIdList.Contains(b.UnitId.Value))))
            .ToListAsync(ct);

        var busy = await db.Appointments.AsNoTracking()
            .Where(a => a.StartUtc < to && a.EndUtc > from && Appointment.ActiveStatuses.Contains(a.Status)
                        && (dentistIds.Contains(a.DentistId) || unitIdList.Contains(a.UnitId))
                        && (excludeAppointmentId == null || a.Id != excludeAppointmentId))
            .Select(a => new { a.DentistId, a.UnitId, a.StartUtc, a.EndUtc }).ToListAsync(ct);

        var dentistInputs = dentists.Select(d => new DentistInput(
            d.Id, d.DisplayOrder,
            working.Where(w => w.DentistId == d.Id).Select(w => new WeeklyRange(w.DayOfWeek, w.Start, w.End)).ToList(),
            breaks.Where(b => b.DentistId == d.Id).Select(b => new WeeklyRange(b.DayOfWeek, b.Start, b.End)).ToList(),
            busy.Where(a => a.DentistId == d.Id).Select(a => new Interval(a.StartUtc, a.EndUtc)).ToList(),
            timeOffs.Where(t => t.DentistId == null || t.DentistId == d.Id).Select(t => new Interval(t.StartUtc, t.EndUtc)).ToList(),
            reserved.Where(b => b.DentistId == d.Id).Select(b => new Interval(b.StartUtc, b.EndUtc)).ToList())).ToList();

        var unitInputs = units.Select(u => new UnitInput(
            u.Id, u.DisplayOrder,
            busy.Where(a => a.UnitId == u.Id).Select(a => new Interval(a.StartUtc, a.EndUtc)).ToList(),
            reserved.Where(b => b.UnitId == u.Id).Select(b => new Interval(b.StartUtc, b.EndUtc)).ToList())).ToList();

        return new Inputs(dentistInputs, unitInputs);
    }
}
