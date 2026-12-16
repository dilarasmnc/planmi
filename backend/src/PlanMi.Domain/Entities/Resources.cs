using PlanMi.Domain.Common;
using PlanMi.Domain.Enums;

namespace PlanMi.Domain.Entities;

/// <summary>Hekim profili. Girişi olan hekimlerde UserId dolu (Dentist rolündeki kullanıcı).</summary>
public class Dentist : Entity, IClinicScoped
{
    public Guid ClinicId { get; set; }
    public Guid? UserId { get; set; }
    public User? User { get; set; }
    public string FullName { get; set; } = "";
    /// <summary>Ünvan, ör. "Dt.", "Uzm. Dt.", "Prof. Dr." — çevrilmez.</summary>
    public string? Title { get; set; }
    public LocalizedText Specialty { get; set; } = new();
    public LocalizedText Education { get; set; } = new();
    public LocalizedText Bio { get; set; } = new();
    public int? ExperienceYears { get; set; }
    public string? PhotoUrl { get; set; }
    public bool IsBookableOnline { get; set; } = true;
    public bool IsVisibleOnPage { get; set; } = true;
    public int DisplayOrder { get; set; }
    public bool IsActive { get; set; } = true;

    public List<DentistTreatmentType> TreatmentTypes { get; set; } = new();
    public List<WorkingHour> WorkingHours { get; set; } = new();
    public List<BreakTime> Breaks { get; set; } = new();
}

public class TreatmentType : Entity, IClinicScoped
{
    public Guid ClinicId { get; set; }
    public LocalizedText Name { get; set; } = new();
    public LocalizedText Description { get; set; } = new();
    public int DurationMinutes { get; set; } = 30;
    public bool IsMultiSession { get; set; }
    public int? DefaultSessionCount { get; set; }
    public int? DefaultSessionIntervalDays { get; set; }
    /// <summary>Acil/ağrılı hasta randevusu türü; acil bloklarına yerleşebilir.</summary>
    public bool IsEmergencyType { get; set; }
    public bool IsOnlineBookable { get; set; } = true;
    /// <summary>Yalnızca iç kullanım; herkese açık sayfada fiyat gösterilmez (yönetmelik).</summary>
    public decimal? Price { get; set; }
    public bool IsActive { get; set; } = true;
    public int DisplayOrder { get; set; }

    public List<TreatmentTypeUnit> AllowedUnits { get; set; } = new();
}

public class DentistTreatmentType
{
    public Guid DentistId { get; set; }
    public Guid TreatmentTypeId { get; set; }
    public TreatmentType? TreatmentType { get; set; }
}

/// <summary>Diş ünitesi (koltuk). Randevu hem hekimi hem üniteyi meşgul eder.</summary>
public class Unit : Entity, IClinicScoped
{
    public Guid ClinicId { get; set; }
    public string Name { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public int DisplayOrder { get; set; }
}

/// <summary>Bu tedavi yalnızca bu ünitelerde yapılabilir. Kayıt yoksa tüm üniteler uygundur.</summary>
public class TreatmentTypeUnit
{
    public Guid TreatmentTypeId { get; set; }
    public Guid UnitId { get; set; }
}

/// <summary>Haftalık çalışma aralığı (klinik saat diliminde). Bir güne birden çok aralık girilebilir.</summary>
public class WorkingHour : Entity
{
    public Guid DentistId { get; set; }
    public DayOfWeek DayOfWeek { get; set; }
    public TimeOnly Start { get; set; }
    public TimeOnly End { get; set; }
}

/// <summary>Haftalık tekrarlayan mola (ör. öğle arası), klinik saat diliminde.</summary>
public class BreakTime : Entity
{
    public Guid DentistId { get; set; }
    public DayOfWeek DayOfWeek { get; set; }
    public TimeOnly Start { get; set; }
    public TimeOnly End { get; set; }
}

/// <summary>İzin / tatil. DentistId null ise tüm klinik kapalıdır (resmî tatil vb.).</summary>
public class TimeOff : Entity, IClinicScoped
{
    public Guid ClinicId { get; set; }
    public Guid? DentistId { get; set; }
    public DateTime StartUtc { get; set; }
    public DateTime EndUtc { get; set; }
    public TimeOffType Type { get; set; } = TimeOffType.Leave;
    public string? Reason { get; set; }
}

/// <summary>Acil hastalar için ayrılmış takvim bloğu. Normal randevular buraya yerleşemez.</summary>
public class ReservedBlock : Entity, IClinicScoped
{
    public Guid ClinicId { get; set; }
    public Guid DentistId { get; set; }
    public Guid? UnitId { get; set; }
    public DateTime StartUtc { get; set; }
    public DateTime EndUtc { get; set; }
    public ReservedBlockType Type { get; set; } = ReservedBlockType.Emergency;
    public string? Note { get; set; }
}

/// <summary>Tanıtım sayfasında gösterilen klinik çalışma saatleri (klinik saat diliminde).</summary>
public class ClinicOpeningHour : Entity, IClinicScoped
{
    public Guid ClinicId { get; set; }
    public DayOfWeek DayOfWeek { get; set; }
    public TimeOnly? Open { get; set; }
    public TimeOnly? Close { get; set; }
    public bool IsClosed { get; set; }
}
