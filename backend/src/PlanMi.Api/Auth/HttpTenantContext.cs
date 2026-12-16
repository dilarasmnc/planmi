using PlanMi.Application.Abstractions;
using PlanMi.Domain.Enums;

namespace PlanMi.Api.Auth;

/// <summary>Tenant bilgisini yalnızca doğrulanmış JWT claim'lerinden okur.</summary>
public sealed class HttpTenantContext(IHttpContextAccessor accessor) : ITenantContext
{
    private System.Security.Claims.ClaimsPrincipal? User =>
        accessor.HttpContext?.User.Identity?.IsAuthenticated == true ? accessor.HttpContext.User : null;

    public Guid? UserId => Guid.TryParse(User?.FindFirst(PlanMiClaims.Subject)?.Value, out var id) ? id : null;
    public UserRole? Role => Enum.TryParse<UserRole>(User?.FindFirst(PlanMiClaims.Role)?.Value, out var r) ? r : null;
    public Guid? ClinicId => Guid.TryParse(User?.FindFirst(PlanMiClaims.ClinicId)?.Value, out var id) ? id : null;
    public bool IsSuperAdminViewSession => Role == UserRole.SuperAdmin && User?.FindFirst(PlanMiClaims.ViewMode) is not null;
    public bool IsEditMode => User?.FindFirst(PlanMiClaims.ViewMode)?.Value == "edit";
    public string? IpAddress => accessor.HttpContext?.Connection.RemoteIpAddress?.ToString();
}
