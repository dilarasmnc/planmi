using System.Text.Json;
using PlanMi.Application.Abstractions;
using PlanMi.Domain.Entities;
using PlanMi.Infrastructure.Persistence;

namespace PlanMi.Infrastructure.Auditing;

public sealed class AuditLogger(AppDbContext db, ITenantContext tenant) : IAuditLogger
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public void Add(string action, string? entityType = null, string? entityId = null, object? details = null, Guid? clinicId = null)
        => db.AuditLogs.Add(Build(action, entityType, entityId, details, clinicId));

    public async Task WriteAsync(string action, string? entityType = null, string? entityId = null, object? details = null, Guid? clinicId = null, CancellationToken ct = default)
    {
        db.AuditLogs.Add(Build(action, entityType, entityId, details, clinicId));
        await db.SaveChangesAsync(ct);
    }

    private AuditLog Build(string action, string? entityType, string? entityId, object? details, Guid? clinicId) => new()
    {
        ActorUserId = tenant.UserId,
        ActorRole = tenant.Role,
        ClinicId = clinicId ?? tenant.ClinicId,
        Action = action,
        EntityType = entityType,
        EntityId = entityId,
        Details = details is null ? null : details as string ?? JsonSerializer.Serialize(details, Json),
        IpAddress = tenant.IpAddress,
    };
}
