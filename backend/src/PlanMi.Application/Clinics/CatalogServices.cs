using Microsoft.EntityFrameworkCore;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Common;
using PlanMi.Domain.Common;
using PlanMi.Domain.Entities;

namespace PlanMi.Application.Clinics;

// ---------------- Tedavi türleri ----------------

public sealed record TreatmentTypeDto(Guid Id, LocalizedText Name, LocalizedText Description, int DurationMinutes,
    bool IsMultiSession, int? DefaultSessionCount, int? DefaultSessionIntervalDays, bool IsEmergencyType,
    bool IsOnlineBookable, decimal? Price, bool IsActive, int DisplayOrder, IReadOnlyList<Guid> AllowedUnitIds);

public sealed record SaveTreatmentTypeRequest(LocalizedText Name, LocalizedText? Description, int DurationMinutes,
    bool IsMultiSession, int? DefaultSessionCount, int? DefaultSessionIntervalDays, bool IsEmergencyType,
    bool IsOnlineBookable, decimal? Price, bool IsActive, int DisplayOrder, IReadOnlyList<Guid>? AllowedUnitIds,
    bool? AddToAllDentists = null);

public sealed class TreatmentTypeService(IAppDbContext db, ClinicAccess access)
{
    public async Task<IReadOnlyList<TreatmentTypeDto>> ListAsync(bool includeInactive, CancellationToken ct)
    {
        var items = await db.TreatmentTypes.AsNoTracking().Include(t => t.AllowedUnits)
            .Where(t => includeInactive || t.IsActive).OrderBy(t => t.DisplayOrder).ToListAsync(ct);
        return items.Select(ToDto).ToList();
    }

    public async Task<TreatmentTypeDto> CreateAsync(SaveTreatmentTypeRequest r, CancellationToken ct)
    {
        access.EnsureAdmin();
        var t = new TreatmentType();
        await ApplyAsync(t, r, ct);
        db.TreatmentTypes.Add(t);
        // "Tüm hekimlere ekle" (yalnızca oluştururken; verilmezse true). Hekim listesi boş olan hekime randevu
        // atanamadığı için yeni tedavi varsayılan olarak herkese eklenir; yönetici istemediğinden kaldırır.
        if (r.AddToAllDentists ?? true)
            foreach (var dentistId in await db.Dentists.Select(d => d.Id).ToListAsync(ct))
                db.DentistTreatmentTypes.Add(new DentistTreatmentType { DentistId = dentistId, TreatmentTypeId = t.Id });
        await db.SaveChangesAsync(ct);
        return ToDto(t);
    }

    public async Task<TreatmentTypeDto> UpdateAsync(Guid id, SaveTreatmentTypeRequest r, CancellationToken ct)
    {
        access.EnsureAdmin();
        var t = await db.TreatmentTypes.Include(x => x.AllowedUnits).FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundAppException("treatmentType.notFound");
        await ApplyAsync(t, r, ct);
        await db.SaveChangesAsync(ct);
        return ToDto(t);
    }

    /// <summary>Geçmiş randevular bozulmasın diye silinmez, pasifleştirilir.</summary>
    public async Task DeactivateAsync(Guid id, CancellationToken ct)
    {
        access.EnsureAdmin();
        var t = await db.TreatmentTypes.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundAppException("treatmentType.notFound");
        t.IsActive = false;
        await db.SaveChangesAsync(ct);
    }

    private async Task ApplyAsync(TreatmentType t, SaveTreatmentTypeRequest r, CancellationToken ct)
    {
        if (r.DurationMinutes is < 5 or > 480) throw Bad("durationMinutes", "validation.range");
        if (r.IsMultiSession && (r.DefaultSessionCount is null or < 2 or > 20 || r.DefaultSessionIntervalDays is null or < 1 or > 365))
            throw Bad("defaultSessionCount", "validation.multiSession");
        if (r.Price is < 0) throw Bad("price", "validation.range");

        var unitIds = (r.AllowedUnitIds ?? []).Distinct().ToList();
        if (unitIds.Count > 0 && await db.Units.CountAsync(u => unitIds.Contains(u.Id), ct) != unitIds.Count)
            throw Bad("allowedUnitIds", "unit.notFound");

        t.Name = Localized.Clean(r.Name, "name", 150, required: true);
        t.Description = Localized.Clean(r.Description, "description", 4000);
        t.DurationMinutes = r.DurationMinutes;
        t.IsMultiSession = r.IsMultiSession;
        t.DefaultSessionCount = r.IsMultiSession ? r.DefaultSessionCount : null;
        t.DefaultSessionIntervalDays = r.IsMultiSession ? r.DefaultSessionIntervalDays : null;
        t.IsEmergencyType = r.IsEmergencyType;
        t.IsOnlineBookable = r.IsOnlineBookable;
        t.Price = r.Price;
        t.IsActive = r.IsActive;
        t.DisplayOrder = r.DisplayOrder;
        t.AllowedUnits.RemoveAll(a => !unitIds.Contains(a.UnitId));
        foreach (var uid in unitIds.Where(uid => t.AllowedUnits.All(a => a.UnitId != uid)))
            t.AllowedUnits.Add(new TreatmentTypeUnit { TreatmentTypeId = t.Id, UnitId = uid });
    }

    private static TreatmentTypeDto ToDto(TreatmentType t) => new(t.Id, Localized.Copy(t.Name), Localized.Copy(t.Description),
        t.DurationMinutes, t.IsMultiSession, t.DefaultSessionCount, t.DefaultSessionIntervalDays, t.IsEmergencyType,
        t.IsOnlineBookable, t.Price, t.IsActive, t.DisplayOrder, t.AllowedUnits.Select(a => a.UnitId).ToList());

    internal static ValidationAppException Bad(string field, string code) =>
        new(code, field, new Dictionary<string, string[]> { [field] = [code] });
}

// ---------------- Üniteler ----------------

public sealed record UnitDto(Guid Id, string Name, bool IsActive, int DisplayOrder);
public sealed record SaveUnitRequest(string Name, bool IsActive, int DisplayOrder);

public sealed class UnitService(IAppDbContext db, ClinicAccess access)
{
    public async Task<IReadOnlyList<UnitDto>> ListAsync(bool includeInactive, CancellationToken ct) =>
        await db.Units.AsNoTracking().Where(u => includeInactive || u.IsActive).OrderBy(u => u.DisplayOrder).ThenBy(u => u.Name)
            .Select(u => new UnitDto(u.Id, u.Name, u.IsActive, u.DisplayOrder)).ToListAsync(ct);

    public async Task<UnitDto> CreateAsync(SaveUnitRequest r, CancellationToken ct)
    {
        access.EnsureAdmin();
        var u = new Unit { Name = Validate.Required(r.Name, "name", 100), IsActive = r.IsActive, DisplayOrder = r.DisplayOrder };
        db.Units.Add(u);
        await db.SaveChangesAsync(ct);
        return new(u.Id, u.Name, u.IsActive, u.DisplayOrder);
    }

    public async Task<UnitDto> UpdateAsync(Guid id, SaveUnitRequest r, CancellationToken ct)
    {
        access.EnsureAdmin();
        var u = await db.Units.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundAppException("unit.notFound");
        u.Name = Validate.Required(r.Name, "name", 100);
        u.IsActive = r.IsActive;
        u.DisplayOrder = r.DisplayOrder;
        await db.SaveChangesAsync(ct);
        return new(u.Id, u.Name, u.IsActive, u.DisplayOrder);
    }

    public async Task DeactivateAsync(Guid id, CancellationToken ct)
    {
        access.EnsureAdmin();
        var u = await db.Units.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundAppException("unit.notFound");
        u.IsActive = false;
        await db.SaveChangesAsync(ct);
    }
}
