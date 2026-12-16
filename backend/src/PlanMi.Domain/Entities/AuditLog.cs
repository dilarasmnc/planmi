using PlanMi.Domain.Common;
using PlanMi.Domain.Enums;

namespace PlanMi.Domain.Entities;

/// <summary>Kim, ne zaman, ne yaptı. Silinmez/güncellenmez.</summary>
public class AuditLog : Entity
{
    public Guid? ActorUserId { get; set; }
    public UserRole? ActorRole { get; set; }
    public Guid? ClinicId { get; set; }
    public string Action { get; set; } = "";
    public string? EntityType { get; set; }
    public string? EntityId { get; set; }
    public string? Details { get; set; }
    public string? IpAddress { get; set; }
}
