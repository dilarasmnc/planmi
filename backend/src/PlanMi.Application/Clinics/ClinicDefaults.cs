using PlanMi.Domain.Common;
using PlanMi.Domain.Entities;

namespace PlanMi.Application.Clinics;

/// <summary>Yeni diş kliniği için başlangıç verileri. Klinik hepsini panelden düzenleyebilir/silebilir.</summary>
public static class ClinicDefaults
{
    private static LocalizedText L(string tr, string en) => new() { Tr = tr, En = en };

    public static IEnumerable<TreatmentType> TreatmentTypes(Guid clinicId)
    {
        var order = 0;
        TreatmentType T(string tr, string en, int minutes, bool multi = false, int? sessions = null, int? interval = null, bool emergency = false) => new()
        {
            ClinicId = clinicId, Name = L(tr, en), Description = new LocalizedText(), DurationMinutes = minutes,
            IsMultiSession = multi, DefaultSessionCount = sessions, DefaultSessionIntervalDays = interval,
            IsEmergencyType = emergency, DisplayOrder = order++,
        };
        return
        [
            T("Muayene", "Examination", 30),
            T("Dolgu", "Filling", 45),
            T("Kanal tedavisi", "Root canal treatment", 60, multi: true, sessions: 3, interval: 7),
            T("Diş taşı temizliği", "Scaling (tartar removal)", 30),
            T("Diş çekimi", "Tooth extraction", 30),
            T("İmplant", "Dental implant", 60, multi: true, sessions: 2, interval: 90),
            T("Ortodonti kontrolü", "Orthodontic check-up", 20),
            T("Acil muayene (ağrı, şişlik, kanama)", "Emergency visit (pain, swelling, bleeding)", 20, emergency: true),
        ];
    }

    public static Unit FirstUnit(Guid clinicId) => new() { ClinicId = clinicId, Name = "Ünite 1", DisplayOrder = 0 };

    public static IEnumerable<ClinicOpeningHour> OpeningHours(Guid clinicId) =>
        Enum.GetValues<DayOfWeek>().Select(d => d switch
        {
            DayOfWeek.Sunday => new ClinicOpeningHour { ClinicId = clinicId, DayOfWeek = d, IsClosed = true },
            DayOfWeek.Saturday => new ClinicOpeningHour { ClinicId = clinicId, DayOfWeek = d, Open = new(9, 0), Close = new(14, 0) },
            _ => new ClinicOpeningHour { ClinicId = clinicId, DayOfWeek = d, Open = new(9, 0), Close = new(18, 0) },
        });
}
