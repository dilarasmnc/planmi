using Microsoft.EntityFrameworkCore;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Common;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;

namespace PlanMi.Application.Clinics;

public sealed record ClinicSettingsDto(
    Guid Id, string Name, string Slug, ClinicStatus Status, string TimeZoneId, Language DefaultLanguage,
    string? Phone, string? Email, string? Address, string? City, string? District, double? Latitude, double? Longitude,
    int SlotStepMinutes, bool OnlineBookingAutoConfirm, int PatientChangeDeadlineHours, bool Reminder2hEnabled,
    int PatientDataRetentionMonths, int ComplaintRetentionDays, int OnlineBookingMinLeadHours, int OnlineBookingMaxDaysAhead,
    bool CheckupReminderEnabled);

public sealed record UpdateClinicSettingsRequest(
    string Name, Language DefaultLanguage, string? Phone, string? Email, string? Address, string? City, string? District,
    double? Latitude, double? Longitude, int SlotStepMinutes, bool OnlineBookingAutoConfirm, int PatientChangeDeadlineHours,
    bool Reminder2hEnabled, int PatientDataRetentionMonths, int ComplaintRetentionDays, string? TimeZoneId = null,
    int? OnlineBookingMinLeadHours = null, int? OnlineBookingMaxDaysAhead = null, bool? CheckupReminderEnabled = null);

public sealed record OpeningHourDto(DayOfWeek DayOfWeek, TimeOnly? Open, TimeOnly? Close, bool IsClosed);

/// <summary>Klinik bilgileri ve randevu/KVKK ayarları. Slug ve saat dilimi yalnızca süper admin tarafından değişir.</summary>
public sealed class ClinicSettingsService(IAppDbContext db, ClinicAccess access, IAuditLogger audit)
{
    public static readonly int[] AllowedSlotSteps = [5, 10, 15, 20, 30, 60];

    public async Task<ClinicSettingsDto> GetAsync(CancellationToken ct) => ToDto(await LoadAsync(ct));

    public async Task<ClinicSettingsDto> UpdateAsync(UpdateClinicSettingsRequest r, CancellationToken ct)
    {
        access.EnsureAdmin();
        var c = await LoadAsync(ct);
        if (!AllowedSlotSteps.Contains(r.SlotStepMinutes)) throw Field("slotStepMinutes", "validation.slotStep");
        if (r.PatientChangeDeadlineHours is < 0 or > 168) throw Field("patientChangeDeadlineHours", "validation.range");
        // Yasal saklama süreleri: hasta verisi 12–240 ay, şikâyet metni 30–3650 gün.
        if (r.PatientDataRetentionMonths is < 12 or > 240) throw Field("patientDataRetentionMonths", "validation.range");
        if (r.ComplaintRetentionDays is < 30 or > 3650) throw Field("complaintRetentionDays", "validation.range");
        // Online randevu penceresi: en az X saat önce (0–168), en fazla Y gün sonra (1–365). Verilmezse değişmez.
        if (r.OnlineBookingMinLeadHours is < 0 or > 168) throw Field("onlineBookingMinLeadHours", "validation.range");
        if (r.OnlineBookingMaxDaysAhead is < 1 or > 365) throw Field("onlineBookingMaxDaysAhead", "validation.range");
        if (r.Latitude is < -90 or > 90 || r.Longitude is < -180 or > 180) throw Field("latitude", "validation.range");

        // Saat dilimi tüm çalışma planlarının anlamını değiştirir: yalnızca süper admin (görüntüleme oturumu, düzenleme modu).
        if (r.TimeZoneId is { } tzId && tzId != c.TimeZoneId)
        {
            if (!access.IsSuperAdminViewSession) throw new ForbiddenAppException("clinic.timeZoneSuperAdminOnly");
            c.TimeZoneId = Validate.TimeZone(tzId);
        }
        c.Name = Validate.Required(r.Name, "name", 200);
        c.DefaultLanguage = r.DefaultLanguage;
        c.Phone = Validate.Optional(r.Phone, "phone", 32);
        c.Email = string.IsNullOrWhiteSpace(r.Email) ? null : Validate.Email(r.Email);
        c.Address = Validate.Optional(r.Address, "address", 500);
        c.City = Validate.Optional(r.City, "city", 100);
        c.District = Validate.Optional(r.District, "district", 100);
        c.Latitude = r.Latitude;
        c.Longitude = r.Longitude;
        c.SlotStepMinutes = r.SlotStepMinutes;
        c.OnlineBookingAutoConfirm = r.OnlineBookingAutoConfirm;
        c.PatientChangeDeadlineHours = r.PatientChangeDeadlineHours;
        c.Reminder2hEnabled = r.Reminder2hEnabled;
        c.PatientDataRetentionMonths = r.PatientDataRetentionMonths;
        c.ComplaintRetentionDays = r.ComplaintRetentionDays;
        if (r.OnlineBookingMinLeadHours is { } lead) c.OnlineBookingMinLeadHours = lead;
        if (r.OnlineBookingMaxDaysAhead is { } days) c.OnlineBookingMaxDaysAhead = days;
        if (r.CheckupReminderEnabled is { } checkup) c.CheckupReminderEnabled = checkup;
        audit.Add("clinic.settings.update", nameof(Clinic), c.Id.ToString(), r);
        await db.SaveChangesAsync(ct);
        return ToDto(c);
    }

    public async Task<IReadOnlyList<OpeningHourDto>> GetOpeningHoursAsync(CancellationToken ct) =>
        (await db.ClinicOpeningHours.AsNoTracking().ToListAsync(ct))
            .OrderBy(h => ((int)h.DayOfWeek + 6) % 7) // Pazartesi ilk
            .Select(h => new OpeningHourDto(h.DayOfWeek, h.Open, h.Close, h.IsClosed)).ToList();

    public async Task<IReadOnlyList<OpeningHourDto>> SetOpeningHoursAsync(IReadOnlyList<OpeningHourDto> hours, CancellationToken ct)
    {
        access.EnsureAdmin();
        if (hours.Select(h => h.DayOfWeek).Distinct().Count() != hours.Count) throw new ValidationAppException("validation.duplicateDay");
        foreach (var h in hours.Where(h => !h.IsClosed))
            if (h.Open is null || h.Close is null || h.Open >= h.Close) throw new ValidationAppException("validation.timeRange");

        db.ClinicOpeningHours.RemoveRange(await db.ClinicOpeningHours.ToListAsync(ct));
        db.ClinicOpeningHours.AddRange(hours.Select(h => new ClinicOpeningHour
        {
            DayOfWeek = h.DayOfWeek, IsClosed = h.IsClosed, Open = h.IsClosed ? null : h.Open, Close = h.IsClosed ? null : h.Close,
        }));
        await db.SaveChangesAsync(ct);
        return await GetOpeningHoursAsync(ct);
    }

    private async Task<Clinic> LoadAsync(CancellationToken ct) =>
        await db.Clinics.FirstOrDefaultAsync(c => c.Id == access.ClinicId, ct) ?? throw new NotFoundAppException("clinic.notFound");

    private static ValidationAppException Field(string field, string code) =>
        new(code, field, new Dictionary<string, string[]> { [field] = [code] });

    private static ClinicSettingsDto ToDto(Clinic c) => new(c.Id, c.Name, c.Slug, c.Status, c.TimeZoneId, c.DefaultLanguage,
        c.Phone, c.Email, c.Address, c.City, c.District, c.Latitude, c.Longitude, c.SlotStepMinutes, c.OnlineBookingAutoConfirm,
        c.PatientChangeDeadlineHours, c.Reminder2hEnabled, c.PatientDataRetentionMonths, c.ComplaintRetentionDays,
        c.OnlineBookingMinLeadHours, c.OnlineBookingMaxDaysAhead, c.CheckupReminderEnabled);
}
