using Microsoft.EntityFrameworkCore;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Admin;
using PlanMi.Application.Auth;
using PlanMi.Application.Common;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;

namespace PlanMi.Application.Staff;

public sealed record StaffItem(Guid Id, string Email, string FullName, UserRole Role, bool IsActive, Language PreferredLanguage, DateTime? LastLoginAtUtc);
public sealed record CreateStaffRequest(string FullName, string Email, UserRole Role, Language PreferredLanguage = Language.Tr);
public sealed record UpdateStaffRequest(string FullName, UserRole Role, bool IsActive, Language PreferredLanguage);

/// <summary>
/// Klinik yöneticisinin kendi personelini yönetmesi. Klinik her zaman token'dan (ITenantContext) gelir;
/// başka kliniğin kullanıcısına erişim NotFound döner (varlığı da sızdırılmaz).
/// </summary>
public sealed class StaffService(
    IAppDbContext db, ITenantContext tenant, SuperAdminService users, PasswordResetService resets, IClock clock, IAuditLogger audit)
{
    private static readonly UserRole[] ClinicRoles = [UserRole.ClinicAdmin, UserRole.Dentist, UserRole.Receptionist];

    private Guid ClinicId => tenant.ClinicId ?? throw new ForbiddenAppException("tenant.noClinic");

    public async Task<IReadOnlyList<StaffItem>> ListAsync(CancellationToken ct) =>
        await db.Users.AsNoTracking().Where(u => u.ClinicId == ClinicId).OrderBy(u => u.FullName)
            .Select(u => new StaffItem(u.Id, u.Email, u.FullName, u.Role, u.IsActive, u.PreferredLanguage, u.LastLoginAtUtc))
            .ToListAsync(ct);

    public async Task<CreateUserResult> CreateAsync(CreateStaffRequest req, CancellationToken ct)
    {
        EnsureClinicRole(req.Role);
        var user = await users.NewUserAsync(ClinicId, req.FullName, req.Email, req.Role, req.PreferredLanguage, ct);
        db.Users.Add(user);
        audit.Add("clinic.staff.create", nameof(User), user.Id.ToString(), new { user.Email, user.Role });
        await db.SaveChangesAsync(ct);
        var sent = await resets.IssueAsync(user, isInvitation: true, initiatedBy: tenant.UserId, ct);
        return new(user.Id, sent);
    }

    public async Task<StaffItem> UpdateAsync(Guid id, UpdateStaffRequest req, CancellationToken ct)
    {
        EnsureClinicRole(req.Role);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id && u.ClinicId == ClinicId, ct)
                   ?? throw new NotFoundAppException("user.notFound");
        var losingAdmin = user.Role == UserRole.ClinicAdmin && user.IsActive && (req.Role != UserRole.ClinicAdmin || !req.IsActive);
        if (losingAdmin)
        {
            if (user.Id == tenant.UserId) throw new ForbiddenAppException("user.cannotDemoteSelf");
            var others = await db.Users.CountAsync(u => u.ClinicId == ClinicId && u.Role == UserRole.ClinicAdmin && u.IsActive && u.Id != id, ct);
            if (others == 0) throw new ConflictAppException("user.lastClinicAdmin", "Clinic must have at least one active admin");
        }

        var before = new { user.FullName, user.Role, user.IsActive };
        var roleOrStatusChanged = user.Role != req.Role || user.IsActive != req.IsActive;
        user.FullName = Validate.Required(req.FullName, "fullName", 200);
        user.Role = req.Role;
        user.IsActive = req.IsActive;
        user.PreferredLanguage = req.PreferredLanguage;
        if (roleOrStatusChanged)
        {
            user.SecurityStamp++;
            var now = clock.UtcNow;
            foreach (var t in await db.RefreshTokens.Where(t => t.UserId == user.Id && t.RevokedAtUtc == null).ToListAsync(ct))
                t.RevokedAtUtc = now;
        }
        audit.Add("clinic.staff.update", nameof(User), user.Id.ToString(), new { before, after = new { user.FullName, user.Role, user.IsActive } });
        await db.SaveChangesAsync(ct);
        return new(user.Id, user.Email, user.FullName, user.Role, user.IsActive, user.PreferredLanguage, user.LastLoginAtUtc);
    }

    /// <summary>Kaybolan cihaz: personelin tüm oturumları kapanır, hesabı ve şifresi değişmez. Kapatılan oturum sayısını döner.</summary>
    public async Task<int> RevokeSessionsAsync(Guid id, CancellationToken ct)
    {
        if (!await db.Users.AnyAsync(u => u.Id == id && u.ClinicId == ClinicId, ct)) throw new NotFoundAppException("user.notFound");
        return await db.InSessionTransactionAsync(id, async tc =>
        {
            var now = clock.UtcNow;
            var open = await db.RefreshTokens.Where(t => t.UserId == id && t.RevokedAtUtc == null).ToListAsync(tc);
            foreach (var t in open) t.RevokedAtUtc = now;
            audit.Add("clinic.staff.revokeSessions", nameof(User), id.ToString(), new { closedSessions = open.Count });
            await db.SaveChangesAsync(tc);
            return open.Count;
        }, ct);
    }

    public async Task<bool> ResendInvitationAsync(Guid id, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id && u.ClinicId == ClinicId, ct)
                   ?? throw new NotFoundAppException("user.notFound");
        audit.Add("clinic.staff.passwordReset", nameof(User), user.Id.ToString());
        return await resets.IssueAsync(user, isInvitation: user.LastLoginAtUtc is null, initiatedBy: tenant.UserId, ct);
    }

    private static void EnsureClinicRole(UserRole role)
    {
        if (!ClinicRoles.Contains(role)) throw new ValidationAppException("user.invalidRole", "Invalid clinic role");
    }
}
