using PlanMi.Domain.Enums;

namespace PlanMi.Application.Admin;

public sealed record ClinicListItem(Guid Id, string Name, string Slug, ClinicStatus Status, string? City, int UserCount, DateTime CreatedAtUtc);

/// <summary>Süper admin özeti: yalnızca platform sayıları; klinik verisi ve hata ayrıntısı yok (ayrıntı: Zamanlanmış işler).</summary>
public sealed record PlatformSummary(int ClinicsTotal, int ClinicsActive, int ClinicsSuspended, int UserCount, LastJobRun? LastKvkkRun);
public sealed record LastJobRun(DateTime StartedAtUtc, JobTrigger Trigger, int ErrorCount);

public sealed record ClinicDetail(
    Guid Id, string Name, string Slug, ClinicType ClinicType, ClinicStatus Status, string TimeZoneId, Language DefaultLanguage,
    string? Phone, string? Email, string? Address, string? City, string? District,
    DateTime CreatedAtUtc, DateTime? SuspendedAtUtc, string? SuspendReason);

public sealed record CreateClinicRequest(
    string Name, string Slug, string? Phone, string? Email, string? Address, string? City, string? District,
    string AdminFullName, string AdminEmail, Language AdminLanguage = Language.Tr);

public sealed record CreateClinicResult(Guid ClinicId, Guid AdminUserId, bool InvitationEmailSent);

public sealed record UpdateClinicRequest(
    string Name, string Slug, string? Phone, string? Email, string? Address, string? City, string? District, string? TimeZoneId);

public sealed record SuspendClinicRequest(string Reason);

public sealed record UserListItem(Guid Id, string Email, string FullName, UserRole Role, Guid? ClinicId, string? ClinicName,
    bool IsActive, DateTime? LastLoginAtUtc, DateTime CreatedAtUtc);

public sealed record CreateUserRequest(Guid? ClinicId, string FullName, string Email, UserRole Role, Language PreferredLanguage = Language.Tr);
public sealed record CreateUserResult(Guid UserId, bool InvitationEmailSent);
public sealed record ChangeRoleRequest(UserRole Role);

public sealed record ViewSessionRequest(bool EditMode, string? Reason);
public sealed record ViewSessionResult(string AccessToken, DateTime ExpiresAtUtc, Guid ClinicId, string ClinicName, bool EditMode);

public sealed record AuditLogItem(Guid Id, DateTime CreatedAtUtc, Guid? ActorUserId, string? ActorEmail, UserRole? ActorRole,
    Guid? ClinicId, string Action, string? EntityType, string? EntityId, string? Details, string? IpAddress);
