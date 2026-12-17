using Microsoft.EntityFrameworkCore;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Common;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;

namespace PlanMi.Application.Clinics;

/// <summary><c>AffectedAppointmentCount</c> yalnızca oluşturma yanıtında dolu: aralıktaki aktif randevu sayısı
/// (randevular otomatik iptal edilmez; arayüz personeli uyarır).</summary>
public sealed record TimeOffDto(Guid Id, Guid? DentistId, DateTime StartUtc, DateTime EndUtc, TimeOffType Type, string? Reason,
    int? AffectedAppointmentCount = null);
/// <summary>Zamanlar offset'li ISO 8601 olarak gelir (ör. 2027-01-05T09:00:00+03:00) ve UTC'ye çevrilir.</summary>
public sealed record SaveTimeOffRequest(Guid? DentistId, DateTimeOffset Start, DateTimeOffset End, TimeOffType Type, string? Reason);

public sealed record ReservedBlockDto(Guid Id, Guid DentistId, Guid? UnitId, DateTime StartUtc, DateTime EndUtc, ReservedBlockType Type, string? Note);
public sealed record SaveReservedBlockRequest(Guid DentistId, Guid? UnitId, DateTimeOffset Start, DateTimeOffset End, string? Note);

/// <summary>İzin/tatil ve acil hasta blokları — müsaitlik hesabını daraltan tarihli kayıtlar.</summary>
public sealed class AvailabilityBlocksService(IAppDbContext db, ClinicAccess access)
{
    private static readonly TimeSpan MaxRange = TimeSpan.FromDays(366);

    public async Task<IReadOnlyList<TimeOffDto>> ListTimeOffsAsync(DateTime fromUtc, DateTime toUtc, Guid? dentistId, CancellationToken ct)
    {
        EnsureRange(fromUtc, toUtc);
        return await db.TimeOffs.AsNoTracking()
            .Where(t => t.StartUtc < toUtc && t.EndUtc > fromUtc && (dentistId == null || t.DentistId == dentistId || t.DentistId == null))
            .OrderBy(t => t.StartUtc)
            .Select(t => new TimeOffDto(t.Id, t.DentistId, t.StartUtc, t.EndUtc, t.Type, t.Reason)).ToListAsync(ct);
    }

    /// <summary>Kliniğin tamamı için (DentistId=null) yalnızca yönetici; hekim kendi iznini girebilir.</summary>
    public async Task<TimeOffDto> CreateTimeOffAsync(SaveTimeOffRequest r, CancellationToken ct)
    {
        if (r.DentistId is { } did)
        {
            await EnsureDentistAsync(did, ct);
            await access.EnsureCanEditDentistAvailabilityAsync(did, ct);
        }
        else access.EnsureAdmin();
        var (s, e) = ToUtc(r.Start, r.End);
        var t = new TimeOff { DentistId = r.DentistId, StartUtc = s, EndUtc = e, Type = r.Type, Reason = Validate.Optional(r.Reason, "reason", 500) };
        db.TimeOffs.Add(t);
        await db.SaveChangesAsync(ct);
        var affected = await db.Appointments.CountAsync(a => a.StartUtc < e && a.EndUtc > s
            && Appointment.ActiveStatuses.Contains(a.Status) && a.Status != AppointmentStatus.Completed && a.Status != AppointmentStatus.NoShow
            && (r.DentistId == null || a.DentistId == r.DentistId), ct);
        return new(t.Id, t.DentistId, t.StartUtc, t.EndUtc, t.Type, t.Reason, affected);
    }

    public async Task DeleteTimeOffAsync(Guid id, CancellationToken ct)
    {
        var t = await db.TimeOffs.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundAppException("timeOff.notFound");
        if (t.DentistId is { } did) await access.EnsureCanEditDentistAvailabilityAsync(did, ct);
        else access.EnsureAdmin();
        db.TimeOffs.Remove(t);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<ReservedBlockDto>> ListReservedBlocksAsync(DateTime fromUtc, DateTime toUtc, Guid? dentistId, CancellationToken ct)
    {
        EnsureRange(fromUtc, toUtc);
        return await db.ReservedBlocks.AsNoTracking()
            .Where(b => b.StartUtc < toUtc && b.EndUtc > fromUtc && (dentistId == null || b.DentistId == dentistId))
            .OrderBy(b => b.StartUtc)
            .Select(b => new ReservedBlockDto(b.Id, b.DentistId, b.UnitId, b.StartUtc, b.EndUtc, b.Type, b.Note)).ToListAsync(ct);
    }

    /// <summary>Acil blok: yönetici veya sekreter. Hekimin (veya seçilen ünitenin) mevcut randevusuyla çakışamaz.</summary>
    public async Task<ReservedBlockDto> CreateReservedBlockAsync(SaveReservedBlockRequest r, CancellationToken ct)
    {
        access.EnsureFrontDesk();
        await EnsureDentistAsync(r.DentistId, ct);
        if (r.UnitId is { } uid && !await db.Units.AnyAsync(u => u.Id == uid, ct)) throw new NotFoundAppException("unit.notFound");
        var (s, e) = ToUtc(r.Start, r.End);
        if (e - s > TimeSpan.FromHours(12)) throw new ValidationAppException("validation.range");
        if (await db.ReservedBlocks.AnyAsync(b => b.DentistId == r.DentistId && b.StartUtc < e && b.EndUtc > s, ct))
            throw new ConflictAppException("reservedBlock.overlap");
        if (await db.Appointments.AnyAsync(a => a.StartUtc < e && a.EndUtc > s && Appointment.ActiveStatuses.Contains(a.Status)
                && (a.DentistId == r.DentistId || (r.UnitId != null && a.UnitId == r.UnitId)), ct))
            throw new ConflictAppException("reservedBlock.appointmentConflict");
        var b = new ReservedBlock { DentistId = r.DentistId, UnitId = r.UnitId, StartUtc = s, EndUtc = e, Note = Validate.Optional(r.Note, "note", 500) };
        db.ReservedBlocks.Add(b);
        await db.SaveChangesAsync(ct);
        return new(b.Id, b.DentistId, b.UnitId, b.StartUtc, b.EndUtc, b.Type, b.Note);
    }

    public async Task DeleteReservedBlockAsync(Guid id, CancellationToken ct)
    {
        access.EnsureFrontDesk();
        var b = await db.ReservedBlocks.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundAppException("reservedBlock.notFound");
        db.ReservedBlocks.Remove(b);
        await db.SaveChangesAsync(ct);
    }

    private async Task EnsureDentistAsync(Guid id, CancellationToken ct)
    {
        if (!await db.Dentists.AnyAsync(d => d.Id == id, ct)) throw new NotFoundAppException("dentist.notFound");
    }

    private static (DateTime, DateTime) ToUtc(DateTimeOffset start, DateTimeOffset end)
    {
        var s = start.UtcDateTime;
        var e = end.UtcDateTime;
        if (s >= e) throw new ValidationAppException("validation.timeRange");
        if (e - s > MaxRange) throw new ValidationAppException("validation.range");
        return (s, e);
    }

    private static void EnsureRange(DateTime from, DateTime to)
    {
        if (from >= to || to - from > MaxRange) throw new ValidationAppException("validation.range");
    }
}
