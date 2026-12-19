using PlanMi.Application.Abstractions;
using PlanMi.Domain.Enums;

namespace PlanMi.Api.Auth;

/// <summary>
/// Tenant bilgisini yalnızca doğrulanmış JWT claim'lerinden okur. Herkese açık online randevu isteğinde
/// <see cref="Enter"/> ile slug'dan çözülen kliniğe kapsamlanır; o durumda kullanıcı/rol yok sayılır.
/// </summary>
public sealed class HttpTenantContext(IHttpContextAccessor accessor) : ITenantContext, IPublicClinicScope
{
    private Guid? publicClinicId;

    private System.Security.Claims.ClaimsPrincipal? User =>
        publicClinicId is null && accessor.HttpContext?.User.Identity?.IsAuthenticated == true ? accessor.HttpContext.User : null;

    public void Enter(Guid clinicId)
    {
        if (publicClinicId is { } current && current != clinicId) throw new InvalidOperationException("Public scope already set");
        publicClinicId = clinicId;
    }

    public Guid? UserId => Guid.TryParse(User?.FindFirst(PlanMiClaims.Subject)?.Value, out var id) ? id : null;
    public UserRole? Role => Enum.TryParse<UserRole>(User?.FindFirst(PlanMiClaims.Role)?.Value, out var r) ? r : null;
    public Guid? ClinicId => publicClinicId ?? (Guid.TryParse(User?.FindFirst(PlanMiClaims.ClinicId)?.Value, out var id) ? id : null);
    public bool IsSuperAdminViewSession => Role == UserRole.SuperAdmin && User?.FindFirst(PlanMiClaims.ViewMode) is not null;
    public bool IsEditMode => User?.FindFirst(PlanMiClaims.ViewMode)?.Value == "edit";
    public string? IpAddress => accessor.HttpContext?.Connection.RemoteIpAddress?.ToString();
}
