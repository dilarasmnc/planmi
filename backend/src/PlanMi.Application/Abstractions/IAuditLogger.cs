namespace PlanMi.Application.Abstractions;

public interface IAuditLogger
{
    /// <summary>Audit kaydını değişiklik izleyicisine ekler; çağıranın SaveChanges'i ile birlikte yazılır.</summary>
    void Add(string action, string? entityType = null, string? entityId = null, object? details = null, Guid? clinicId = null);

    /// <summary>Kaydı hemen yazar (ör. yalnızca okuma isteklerinin denetimi).</summary>
    Task WriteAsync(string action, string? entityType = null, string? entityId = null, object? details = null, Guid? clinicId = null, CancellationToken ct = default);
}
