using PlanMi.Domain.Common;
using PlanMi.Domain.Enums;

namespace PlanMi.Domain.Entities;

/// <summary>
/// Personel / platform kullanıcısı. SuperAdmin için ClinicId null'dır.
/// Hastalar kullanıcı değildir (hesapsız, token link ile yönetim).
/// IClinicScoped değildir: kimlik doğrulama tüm kullanıcılar arasında e-posta ile arama yapmalıdır;
/// klinik içi listelemeler servislerde ClinicId ile açıkça filtrelenir.
/// </summary>
public class User : Entity
{
    public Guid? ClinicId { get; set; }
    public Clinic? Clinic { get; set; }
    public string Email { get; set; } = "";
    public string NormalizedEmail { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string FullName { get; set; } = "";
    public UserRole Role { get; set; }
    public bool IsActive { get; set; } = true;
    public Language PreferredLanguage { get; set; } = Language.Tr;
    public DateTime? LastLoginAtUtc { get; set; }
    public int FailedLoginCount { get; set; }
    public DateTime? LockoutEndUtc { get; set; }
    /// <summary>Şifre değişince/sıfırlanınca artar; eski refresh token'lar geçersizleşir.</summary>
    public int SecurityStamp { get; set; }
}

public class RefreshToken : Entity
{
    public Guid UserId { get; set; }
    public User? User { get; set; }
    public string TokenHash { get; set; } = "";
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? RevokedAtUtc { get; set; }
    public Guid? ReplacedByTokenId { get; set; }
}

public class PasswordResetToken : Entity
{
    public Guid UserId { get; set; }
    public User? User { get; set; }
    public string TokenHash { get; set; } = "";
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? UsedAtUtc { get; set; }
    /// <summary>Süper admin tarafından başlatıldıysa onun Id'si.</summary>
    public Guid? InitiatedByUserId { get; set; }
}
