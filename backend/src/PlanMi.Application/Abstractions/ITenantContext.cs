using PlanMi.Domain.Enums;

namespace PlanMi.Application.Abstractions;

/// <summary>İsteği yapan kullanıcı ve aktif klinik. JWT'den doldurulur; ClinicId asla istemci girdisinden gelmez.</summary>
public interface ITenantContext
{
    Guid? UserId { get; }
    UserRole? Role { get; }
    /// <summary>Aktif klinik. Klinik personeli için kendi kliniği; süper admin görüntüleme oturumunda görüntülenen klinik.</summary>
    Guid? ClinicId { get; }
    /// <summary>Süper adminin klinik paneline view-session token ile girdiği istek.</summary>
    bool IsSuperAdminViewSession { get; }
    /// <summary>View-session düzenleme modunda mı (gerekçeyle açılmış).</summary>
    bool IsEditMode { get; }
    string? IpAddress { get; }
}

/// <summary>
/// Herkese açık (anonim) online randevu istekleri için tenant bağlamı: klinik adresteki slug'dan çözülür, istek boyunca
/// o kliniğe kapsamlanır. Böylece tenant filtresi ve klinikler arası yazma koruması açık kalır; personel kuralları
/// (slot, çakışma) aynen kullanılır. Kapsam içinde kullanıcı/rol yoktur: istekle bir personel token'ı gelse bile
/// personel yetkisi kullanılamaz.
/// </summary>
public interface IPublicClinicScope
{
    void Enter(Guid clinicId);
}

public interface IClock
{
    DateTime UtcNow { get; }
}

public sealed class SystemClock : IClock
{
    public DateTime UtcNow => DateTime.UtcNow;
}
