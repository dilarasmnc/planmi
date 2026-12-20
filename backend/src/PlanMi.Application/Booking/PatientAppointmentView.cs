using Microsoft.EntityFrameworkCore;
using PlanMi.Application.Abstractions;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;

namespace PlanMi.Application.Booking;

/// <summary>
/// Hastaya gösterilen randevu özeti (yönetim sayfası + e-postalar). Şikâyet, not, ünite yok. Tenant bağlamından bağımsız
/// çalışır (zamanlanmış işler): filtre yerine açık <c>ClinicId</c> koşulu.
/// </summary>
public static class PatientAppointmentView
{
    public static async Task<PatientAppointmentDto?> LoadAsync(IAppDbContext db, Guid appointmentId, Clinic c, DateTime nowUtc, CancellationToken ct)
    {
        var a = await db.Appointments.IgnoreQueryFilters().AsNoTracking().Where(x => x.Id == appointmentId && x.ClinicId == c.Id)
            .Select(x => new { x.TreatmentTypeId, Treatment = x.TreatmentType!.Name, x.DentistId, Dentist = x.Dentist!.FullName, DentistTitle = x.Dentist.Title,
                x.StartUtc, x.EndUtc, x.Status, x.Patient!.PreferredLanguage })
            .FirstOrDefaultAsync(ct);
        if (a is null) return null;
        var deadline = a.StartUtc.AddHours(-c.PatientChangeDeadlineHours);
        var canChange = (a.Status is AppointmentStatus.Pending or AppointmentStatus.Confirmed) && nowUtc <= deadline;
        return new PatientAppointmentDto(c.Slug, c.Name, c.Phone, Address(c), c.TimeZoneId,
            a.TreatmentTypeId, a.Treatment, a.DentistId, string.IsNullOrWhiteSpace(a.DentistTitle) ? a.Dentist : $"{a.DentistTitle} {a.Dentist}",
            a.StartUtc, a.EndUtc, a.Status, canChange, deadline, a.PreferredLanguage);
    }

    public static string? Address(Clinic c)
    {
        var address = string.Join(", ", new[] { c.Address, string.Join(" / ", new[] { c.District, c.City }.Where(x => !string.IsNullOrWhiteSpace(x))) }
            .Where(x => !string.IsNullOrWhiteSpace(x)));
        return string.IsNullOrEmpty(address) ? null : address;
    }
}
