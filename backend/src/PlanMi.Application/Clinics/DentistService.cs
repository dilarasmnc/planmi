using Microsoft.EntityFrameworkCore;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Common;
using PlanMi.Domain.Common;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;

namespace PlanMi.Application.Clinics;

public sealed record DentistDto(Guid Id, Guid? UserId, string FullName, string? Title, LocalizedText Specialty, LocalizedText Education,
    LocalizedText Bio, int? ExperienceYears, string? PhotoUrl, bool IsBookableOnline, bool IsVisibleOnPage, int DisplayOrder,
    bool IsActive, IReadOnlyList<Guid> TreatmentTypeIds, bool HasNoTreatmentTypes);

public sealed record SaveDentistRequest(Guid? UserId, string FullName, string? Title, LocalizedText? Specialty, LocalizedText? Education,
    LocalizedText? Bio, int? ExperienceYears, bool IsBookableOnline, bool IsVisibleOnPage, int DisplayOrder, bool IsActive,
    IReadOnlyList<Guid>? TreatmentTypeIds);

public sealed record TimeRangeDto(TimeOnly Start, TimeOnly End);
public sealed record DayScheduleDto(DayOfWeek DayOfWeek, IReadOnlyList<TimeRangeDto> Working, IReadOnlyList<TimeRangeDto> Breaks);
public sealed record WeeklyScheduleDto(Guid DentistId, IReadOnlyList<DayScheduleDto> Days);

public sealed class DentistService(IAppDbContext db, ClinicAccess access, IFileStorage storage)
{
    public async Task<IReadOnlyList<DentistDto>> ListAsync(bool includeInactive, CancellationToken ct)
    {
        var list = await db.Dentists.AsNoTracking().Include(d => d.TreatmentTypes)
            .Where(d => includeInactive || d.IsActive).OrderBy(d => d.DisplayOrder).ThenBy(d => d.FullName).ToListAsync(ct);
        return list.Select(ToDto).ToList();
    }

    public async Task<DentistDto> GetAsync(Guid id, CancellationToken ct) => ToDto(await LoadAsync(id, ct));

    public async Task<DentistDto> CreateAsync(SaveDentistRequest r, CancellationToken ct)
    {
        access.EnsureAdmin();
        var d = new Dentist();
        await ApplyAsync(d, r, ct);
        db.Dentists.Add(d);
        await db.SaveChangesAsync(ct);
        return ToDto(d);
    }

    /// <summary>Profil bilgileri yalnızca yönetici tarafından düzenlenir (tanıtım sayfasında da görünür).</summary>
    public async Task<DentistDto> UpdateAsync(Guid id, SaveDentistRequest r, CancellationToken ct)
    {
        access.EnsureAdmin();
        var d = await LoadAsync(id, ct);
        await ApplyAsync(d, r, ct);
        await db.SaveChangesAsync(ct);
        return ToDto(d);
    }

    public async Task<IReadOnlyList<DentistDto>> ReorderAsync(ReorderRequest r, CancellationToken ct)
    {
        access.EnsureAdmin();
        var list = await db.Dentists.Include(d => d.TreatmentTypes).ToListAsync(ct);
        Reorder.Apply(list, r.Ids, d => d.Id, (d, i) => d.DisplayOrder = i);
        await db.SaveChangesAsync(ct);
        return list.OrderBy(d => d.DisplayOrder).Select(ToDto).ToList();
    }

    public async Task DeactivateAsync(Guid id, CancellationToken ct)
    {
        access.EnsureAdmin();
        var d = await LoadAsync(id, ct);
        d.IsActive = false;
        await db.SaveChangesAsync(ct);
    }

    public static readonly string[] AllowedPhotoTypes = ["image/jpeg", "image/png", "image/webp"];
    public const long MaxPhotoBytes = 2 * 1024 * 1024;

    public async Task<DentistDto> SetPhotoAsync(Guid id, Stream content, string contentType, long length, CancellationToken ct)
    {
        access.EnsureAdmin();
        if (!AllowedPhotoTypes.Contains(contentType)) throw new ValidationAppException("file.invalidType");
        if (length is <= 0 or > MaxPhotoBytes) throw new ValidationAppException("file.tooLarge");
        var d = await LoadAsync(id, ct);
        var ext = contentType switch { "image/png" => "png", "image/webp" => "webp", _ => "jpg" };
        // Rastgele dosya adı: eski URL önbellekte kalmaz, tahmin edilemez.
        d.PhotoUrl = await storage.SaveAsync($"clinics/{access.ClinicId}/dentists/{d.Id}/{Guid.NewGuid():N}.{ext}", content, contentType, ct);
        await db.SaveChangesAsync(ct);
        return ToDto(d);
    }

    // ---------------- Haftalık çalışma planı ----------------

    public async Task<WeeklyScheduleDto> GetScheduleAsync(Guid dentistId, CancellationToken ct)
    {
        await LoadAsync(dentistId, ct); // tenant kontrolü
        var working = await db.WorkingHours.AsNoTracking().Where(w => w.DentistId == dentistId).ToListAsync(ct);
        var breaks = await db.BreakTimes.AsNoTracking().Where(b => b.DentistId == dentistId).ToListAsync(ct);
        var days = Enum.GetValues<DayOfWeek>().OrderBy(d => ((int)d + 6) % 7).Select(day => new DayScheduleDto(day,
            working.Where(w => w.DayOfWeek == day).OrderBy(w => w.Start).Select(w => new TimeRangeDto(w.Start, w.End)).ToList(),
            breaks.Where(b => b.DayOfWeek == day).OrderBy(b => b.Start).Select(b => new TimeRangeDto(b.Start, b.End)).ToList())).ToList();
        return new(dentistId, days);
    }

    /// <summary>Haftalık planı tümüyle değiştirir. Yönetici veya hekimin kendisi.</summary>
    public async Task<WeeklyScheduleDto> SetScheduleAsync(Guid dentistId, IReadOnlyList<DayScheduleDto> days, CancellationToken ct)
    {
        await LoadAsync(dentistId, ct);
        await access.EnsureCanEditDentistAvailabilityAsync(dentistId, ct);
        if (days.Select(d => d.DayOfWeek).Distinct().Count() != days.Count) throw new ValidationAppException("validation.duplicateDay");
        foreach (var day in days)
        {
            EnsureNonOverlapping(day.Working);
            EnsureNonOverlapping(day.Breaks);
        }

        db.WorkingHours.RemoveRange(await db.WorkingHours.Where(w => w.DentistId == dentistId).ToListAsync(ct));
        db.BreakTimes.RemoveRange(await db.BreakTimes.Where(b => b.DentistId == dentistId).ToListAsync(ct));
        foreach (var day in days)
        {
            db.WorkingHours.AddRange(day.Working.Select(w => new WorkingHour { DentistId = dentistId, DayOfWeek = day.DayOfWeek, Start = w.Start, End = w.End }));
            db.BreakTimes.AddRange(day.Breaks.Select(b => new BreakTime { DentistId = dentistId, DayOfWeek = day.DayOfWeek, Start = b.Start, End = b.End }));
        }
        await db.SaveChangesAsync(ct);
        return await GetScheduleAsync(dentistId, ct);
    }

    internal static void EnsureNonOverlapping(IReadOnlyList<TimeRangeDto> ranges)
    {
        var sorted = ranges.OrderBy(r => r.Start).ToList();
        for (var i = 0; i < sorted.Count; i++)
        {
            if (sorted[i].Start >= sorted[i].End) throw new ValidationAppException("validation.timeRange");
            if (i > 0 && sorted[i].Start < sorted[i - 1].End) throw new ValidationAppException("validation.overlappingRanges");
        }
    }

    private async Task<Dentist> LoadAsync(Guid id, CancellationToken ct) =>
        await db.Dentists.Include(d => d.TreatmentTypes).FirstOrDefaultAsync(d => d.Id == id, ct)
        ?? throw new NotFoundAppException("dentist.notFound");

    private async Task ApplyAsync(Dentist d, SaveDentistRequest r, CancellationToken ct)
    {
        if (r.ExperienceYears is < 0 or > 70) throw TreatmentTypeService.Bad("experienceYears", "validation.range");

        if (r.UserId is { } uid && uid != d.UserId)
        {
            // Bağlanacak kullanıcı aynı klinikte, Dentist rolünde olmalı ve başka profile bağlı olmamalı.
            var ok = await db.Users.AnyAsync(u => u.Id == uid && u.ClinicId == access.ClinicId && u.Role == UserRole.Dentist, ct);
            if (!ok) throw TreatmentTypeService.Bad("userId", "dentist.invalidUser");
            if (await db.Dentists.AnyAsync(x => x.UserId == uid && x.Id != d.Id, ct))
                throw new ConflictAppException("dentist.userAlreadyLinked");
        }

        // Yeni hekim: liste verilmezse tüm aktif tedavi türleri seçili gelir (yönetici istemediklerini kaldırır).
        // Güncelleme: liste verilmezse mevcut seçim korunur. Boş liste = hiçbir tedavi yok → randevu atanamaz.
        List<Guid> ttIds;
        if (r.TreatmentTypeIds is not null) ttIds = r.TreatmentTypeIds.Distinct().ToList();
        else if (d.CreatedAtUtc == default) // henüz kaydedilmemiş yeni hekim
            ttIds = await db.TreatmentTypes.Where(t => t.IsActive).Select(t => t.Id).ToListAsync(ct);
        else ttIds = d.TreatmentTypes.Select(t => t.TreatmentTypeId).ToList();
        if (ttIds.Count > 0 && await db.TreatmentTypes.CountAsync(t => ttIds.Contains(t.Id), ct) != ttIds.Count)
            throw TreatmentTypeService.Bad("treatmentTypeIds", "treatmentType.notFound");

        d.UserId = r.UserId;
        d.FullName = Validate.Required(r.FullName, "fullName", 200);
        d.Title = Validate.Optional(r.Title, "title", 50);
        d.Specialty = Localized.Clean(r.Specialty, "specialty", 200);
        d.Education = Localized.Clean(r.Education, "education", 1000);
        d.Bio = Localized.Clean(r.Bio, "bio", 4000);
        d.ExperienceYears = r.ExperienceYears;
        d.IsBookableOnline = r.IsBookableOnline;
        d.IsVisibleOnPage = r.IsVisibleOnPage;
        d.DisplayOrder = r.DisplayOrder;
        d.IsActive = r.IsActive;
        d.TreatmentTypes.RemoveAll(x => !ttIds.Contains(x.TreatmentTypeId));
        foreach (var id in ttIds.Where(id => d.TreatmentTypes.All(x => x.TreatmentTypeId != id)))
            d.TreatmentTypes.Add(new DentistTreatmentType { DentistId = d.Id, TreatmentTypeId = id });
    }

    private static DentistDto ToDto(Dentist d) => new(d.Id, d.UserId, d.FullName, d.Title, Localized.Copy(d.Specialty),
        Localized.Copy(d.Education), Localized.Copy(d.Bio), d.ExperienceYears, d.PhotoUrl, d.IsBookableOnline, d.IsVisibleOnPage,
        d.DisplayOrder, d.IsActive, d.TreatmentTypes.Select(t => t.TreatmentTypeId).ToList(), d.TreatmentTypes.Count == 0);
}
