using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Auth;
using PlanMi.Application.Common;
using PlanMi.Domain.Entities;
using PlanMi.Domain.Enums;

namespace PlanMi.Application.Admin;

/// <summary>
/// Platform yönetimi (yalnızca SuperAdmin). Buradaki her değiştirici işlem audit log'a yazılır.
/// </summary>
public sealed class SuperAdminService(
    IAppDbContext db,
    ITenantContext tenant,
    IClock clock,
    IPasswordHasher<User> hasher,
    PasswordResetService resets,
    ITokenService tokens,
    IAuditLogger audit)
{
    // ---------------- Özet ----------------

    /// <summary>
    /// Klinik ve kullanıcı sayıları (kullanıcı: pasifler ve süper adminler dahil, Kullanıcılar sayfasının toplamı) ile işin son gerçek
    /// çalıştırması. Kuru çalıştırma hiçbir şey yapmadığı için "son çalışma" sayılmaz.
    /// </summary>
    public async Task<PlatformSummary> SummaryAsync(string kvkkJobName, CancellationToken ct)
    {
        var active = await db.Clinics.CountAsync(c => c.Status == ClinicStatus.Active, ct);
        var suspended = await db.Clinics.CountAsync(c => c.Status == ClinicStatus.Suspended, ct);
        var users = await db.Users.CountAsync(ct);
        var last = await db.JobRuns.AsNoTracking().Where(r => r.Job == kvkkJobName && !r.DryRun).OrderByDescending(r => r.CreatedAtUtc)
            .Select(r => new LastJobRun(r.CreatedAtUtc, r.Trigger, r.ErrorCount)).FirstOrDefaultAsync(ct);
        return new(active + suspended, active, suspended, users, last);
    }

    // ---------------- Klinikler ----------------

    public async Task<PagedResult<ClinicListItem>> ListClinicsAsync(string? search, ClinicStatus? status, int page, int pageSize, CancellationToken ct)
    {
        (page, pageSize) = Paging(page, pageSize);
        var q = db.Clinics.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(c => c.Name.Contains(s) || c.Slug.Contains(s) || (c.City != null && c.City.Contains(s)));
        }
        if (status is not null) q = q.Where(c => c.Status == status);
        var total = await q.CountAsync(ct);
        var items = await q.OrderBy(c => c.Name).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(c => new ClinicListItem(c.Id, c.Name, c.Slug, c.Status, c.City, c.Users.Count, c.CreatedAtUtc))
            .ToListAsync(ct);
        return new(items, total, page, pageSize);
    }

    public async Task<ClinicDetail> GetClinicAsync(Guid id, CancellationToken ct)
    {
        var c = await db.Clinics.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundAppException("clinic.notFound");
        return ToDetail(c);
    }

    public async Task<CreateClinicResult> CreateClinicAsync(CreateClinicRequest req, CancellationToken ct)
    {
        var clinic = new Clinic
        {
            Name = Validate.Required(req.Name, "name", 200),
            Slug = Validate.Slug(req.Slug),
            Phone = Validate.Optional(req.Phone, "phone", 32),
            Email = req.Email is null or "" ? null : Validate.Email(req.Email),
            Address = Validate.Optional(req.Address, "address", 500),
            City = Validate.Optional(req.City, "city", 100),
            District = Validate.Optional(req.District, "district", 100),
        };
        if (await db.Clinics.AnyAsync(c => c.Slug == clinic.Slug, ct))
            throw new ConflictAppException("clinic.slugTaken", "Slug already in use");

        var admin = await NewUserAsync(clinic.Id, req.AdminFullName, req.AdminEmail, UserRole.ClinicAdmin, req.AdminLanguage, ct);
        db.Clinics.Add(clinic);
        db.Users.Add(admin);
        // Klinik verisi (IClinicScoped) platform bağlamında yazılıyor: bilinçli olarak tenant koruması kapatılır.
        db.DisableTenantGuard();
        db.TreatmentTypes.AddRange(Clinics.ClinicDefaults.TreatmentTypes(clinic.Id));
        db.Units.Add(Clinics.ClinicDefaults.FirstUnit(clinic.Id));
        db.ClinicOpeningHours.AddRange(Clinics.ClinicDefaults.OpeningHours(clinic.Id));
        db.ConsentTexts.AddRange(Consent.ConsentTextService.DefaultsFor(clinic.Id));
        audit.Add("admin.clinic.create", nameof(Clinic), clinic.Id.ToString(), new { clinic.Name, clinic.Slug, adminEmail = admin.Email }, clinic.Id);
        await db.SaveChangesAsync(ct);

        var sent = await resets.IssueAsync(admin, isInvitation: true, initiatedBy: tenant.UserId, ct);
        return new(clinic.Id, admin.Id, sent);
    }

    public async Task<ClinicDetail> UpdateClinicAsync(Guid id, UpdateClinicRequest req, CancellationToken ct)
    {
        var c = await db.Clinics.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundAppException("clinic.notFound");
        var slug = Validate.Slug(req.Slug);
        if (slug != c.Slug && await db.Clinics.AnyAsync(x => x.Slug == slug && x.Id != id, ct))
            throw new ConflictAppException("clinic.slugTaken", "Slug already in use");

        var before = new { c.Name, c.Slug, c.Phone, c.Email, c.Address, c.City, c.District, c.TimeZoneId };
        c.Name = Validate.Required(req.Name, "name", 200);
        c.Slug = slug;
        c.Phone = Validate.Optional(req.Phone, "phone", 32);
        c.Email = req.Email is null or "" ? null : Validate.Email(req.Email);
        c.Address = Validate.Optional(req.Address, "address", 500);
        c.City = Validate.Optional(req.City, "city", 100);
        c.District = Validate.Optional(req.District, "district", 100);
        c.TimeZoneId = Validate.TimeZone(req.TimeZoneId ?? c.TimeZoneId);
        audit.Add("admin.clinic.update", nameof(Clinic), c.Id.ToString(), new { before, after = req }, c.Id);
        await db.SaveChangesAsync(ct);
        return ToDetail(c);
    }

    /// <summary>Askıya alınan kliniğin kullanıcıları giriş yapamaz; açık oturumları (refresh token) kapatılır.</summary>
    public async Task SuspendClinicAsync(Guid id, SuspendClinicRequest req, CancellationToken ct)
    {
        var c = await db.Clinics.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundAppException("clinic.notFound");
        var reason = Validate.Required(req.Reason, "reason", 500);
        c.Status = ClinicStatus.Suspended;
        c.SuspendedAtUtc = clock.UtcNow;
        c.SuspendReason = reason;

        var now = clock.UtcNow;
        var tokensToRevoke = await db.RefreshTokens
            .Where(t => t.RevokedAtUtc == null && t.User!.ClinicId == id).ToListAsync(ct);
        foreach (var t in tokensToRevoke) t.RevokedAtUtc = now;

        audit.Add("admin.clinic.suspend", nameof(Clinic), c.Id.ToString(), new { reason }, c.Id);
        await db.SaveChangesAsync(ct);
    }

    public async Task ActivateClinicAsync(Guid id, CancellationToken ct)
    {
        var c = await db.Clinics.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundAppException("clinic.notFound");
        c.Status = ClinicStatus.Active;
        c.SuspendedAtUtc = null;
        c.SuspendReason = null;
        audit.Add("admin.clinic.activate", nameof(Clinic), c.Id.ToString(), clinicId: c.Id);
        await db.SaveChangesAsync(ct);
    }

    // ---------------- Kullanıcılar ----------------

    public async Task<PagedResult<UserListItem>> ListUsersAsync(Guid? clinicId, UserRole? role, string? search, int page, int pageSize, CancellationToken ct)
    {
        (page, pageSize) = Paging(page, pageSize);
        var q = db.Users.AsNoTracking();
        if (clinicId is not null) q = q.Where(u => u.ClinicId == clinicId);
        if (role is not null) q = q.Where(u => u.Role == role);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(u => u.FullName.Contains(s) || u.Email.Contains(s));
        }
        var total = await q.CountAsync(ct);
        var items = await q.OrderBy(u => u.FullName).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(u => new UserListItem(u.Id, u.Email, u.FullName, u.Role, u.ClinicId, u.Clinic != null ? u.Clinic.Name : null,
                u.IsActive, u.LastLoginAtUtc, u.CreatedAtUtc))
            .ToListAsync(ct);
        return new(items, total, page, pageSize);
    }

    public async Task<CreateUserResult> CreateUserAsync(CreateUserRequest req, CancellationToken ct)
    {
        if (req.Role == UserRole.SuperAdmin)
        {
            if (req.ClinicId is not null) throw new ValidationAppException("user.superAdminNoClinic", "Super admin cannot belong to a clinic");
        }
        else
        {
            if (req.ClinicId is null || !await db.Clinics.AnyAsync(c => c.Id == req.ClinicId, ct))
                throw new ValidationAppException("user.clinicRequired", "Clinic is required for clinic roles");
        }
        var user = await NewUserAsync(req.ClinicId, req.FullName, req.Email, req.Role, req.PreferredLanguage, ct);
        db.Users.Add(user);
        audit.Add("admin.user.create", nameof(User), user.Id.ToString(), new { user.Email, user.Role }, req.ClinicId);
        await db.SaveChangesAsync(ct);
        var sent = await resets.IssueAsync(user, isInvitation: true, initiatedBy: tenant.UserId, ct);
        return new(user.Id, sent);
    }

    /// <summary>Rol değiştirme. Klinik kullanıcıları klinik rolleri arasında değişir; süper adminlik bu uçtan verilmez/alınmaz.</summary>
    public async Task ChangeRoleAsync(Guid userId, ChangeRoleRequest req, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct) ?? throw new NotFoundAppException("user.notFound");
        if (user.Id == tenant.UserId) throw new ForbiddenAppException("user.cannotChangeOwnRole");
        if (user.Role == UserRole.SuperAdmin || req.Role == UserRole.SuperAdmin || !Enum.IsDefined(req.Role))
            throw new ValidationAppException("user.invalidRoleChange", "Super admin role cannot be changed here");
        if (user.Role == UserRole.ClinicAdmin && req.Role != UserRole.ClinicAdmin)
            await EnsureNotLastClinicAdminAsync(user, ct);

        var old = user.Role;
        user.Role = req.Role;
        user.SecurityStamp++;
        await RevokeTokensAsync(user.Id, ct); // yeni rol bir sonraki girişte geçerli olsun
        audit.Add("admin.user.changeRole", nameof(User), user.Id.ToString(), new { from = old, to = req.Role }, user.ClinicId);
        await db.SaveChangesAsync(ct);
    }

    public async Task SetUserActiveAsync(Guid userId, bool active, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct) ?? throw new NotFoundAppException("user.notFound");
        if (user.Id == tenant.UserId) throw new ForbiddenAppException("user.cannotDeactivateSelf");
        if (!active && user.Role == UserRole.ClinicAdmin) await EnsureNotLastClinicAdminAsync(user, ct);
        user.IsActive = active;
        if (!active) await RevokeTokensAsync(user.Id, ct);
        audit.Add(active ? "admin.user.activate" : "admin.user.deactivate", nameof(User), user.Id.ToString(), clinicId: user.ClinicId);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Kullanıcıya şifre sıfırlama e-postası gönderir. Süper admin şifreyi görmez/belirlemez.</summary>
    public async Task<bool> InitiatePasswordResetAsync(Guid userId, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct) ?? throw new NotFoundAppException("user.notFound");
        audit.Add("admin.user.passwordReset", nameof(User), user.Id.ToString(), clinicId: user.ClinicId);
        return await resets.IssueAsync(user, isInvitation: false, initiatedBy: tenant.UserId, ct);
    }

    // ---------------- Klinik paneli görüntüleme ----------------

    /// <summary>
    /// Süper adminin klinik paneline kısa süreli erişimi. Varsayılan salt okunur; düzenleme modu gerekçe ister.
    /// Bu token ile yapılan her istek ayrıca middleware tarafından audit log'a yazılır.
    /// </summary>
    public async Task<ViewSessionResult> StartViewSessionAsync(Guid clinicId, ViewSessionRequest req, CancellationToken ct)
    {
        var clinic = await db.Clinics.AsNoTracking().FirstOrDefaultAsync(c => c.Id == clinicId, ct)
                     ?? throw new NotFoundAppException("clinic.notFound");
        string? reason = null;
        if (req.EditMode)
        {
            reason = Validate.Optional(req.Reason, "reason", 500);
            if (reason is null || reason.Length < 10)
                throw new ValidationAppException("admin.editReasonRequired", "A reason (min 10 chars) is required for edit mode");
        }
        var admin = await db.Users.AsNoTracking().FirstAsync(u => u.Id == tenant.UserId, ct);
        var token = tokens.CreateAccessToken(admin, new ViewSessionClaims(clinicId, req.EditMode, reason));
        await audit.WriteAsync(req.EditMode ? "admin.viewSession.startEdit" : "admin.viewSession.startReadOnly",
            nameof(Clinic), clinicId.ToString(), new { reason, expiresAtUtc = token.ExpiresAtUtc }, clinicId, ct);
        return new(token.Token, token.ExpiresAtUtc, clinic.Id, clinic.Name, req.EditMode);
    }

    // ---------------- Audit log ----------------

    public async Task<PagedResult<AuditLogItem>> ListAuditLogsAsync(Guid? clinicId, Guid? actorUserId, string? action,
        DateTime? fromUtc, DateTime? toUtc, int page, int pageSize, CancellationToken ct)
    {
        (page, pageSize) = Paging(page, pageSize, max: 200);
        var q = db.AuditLogs.AsNoTracking();
        if (clinicId is not null) q = q.Where(a => a.ClinicId == clinicId);
        if (actorUserId is not null) q = q.Where(a => a.ActorUserId == actorUserId);
        if (!string.IsNullOrWhiteSpace(action)) q = q.Where(a => a.Action.StartsWith(action));
        if (fromUtc is not null) q = q.Where(a => a.CreatedAtUtc >= fromUtc);
        if (toUtc is not null) q = q.Where(a => a.CreatedAtUtc < toUtc);
        var total = await q.CountAsync(ct);
        var items = await q.OrderByDescending(a => a.CreatedAtUtc).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(a => new AuditLogItem(a.Id, a.CreatedAtUtc, a.ActorUserId,
                db.Users.Where(u => u.Id == a.ActorUserId).Select(u => u.Email).FirstOrDefault(),
                a.ActorRole, a.ClinicId, a.Action, a.EntityType, a.EntityId, a.Details, a.IpAddress))
            .ToListAsync(ct);
        return new(items, total, page, pageSize);
    }

    // ---------------- Yardımcılar ----------------

    internal async Task<User> NewUserAsync(Guid? clinicId, string fullName, string email, UserRole role, Language lang, CancellationToken ct)
    {
        var mail = Validate.Email(email);
        var norm = Security.NormalizeEmail(mail);
        if (await db.Users.AnyAsync(u => u.NormalizedEmail == norm, ct))
            throw new ConflictAppException("user.emailTaken", "Email already in use");
        var user = new User
        {
            ClinicId = clinicId,
            FullName = Validate.Required(fullName, "fullName", 200),
            Email = mail,
            NormalizedEmail = norm,
            Role = role,
            PreferredLanguage = lang,
        };
        // Kullanılamaz rastgele şifre: kullanıcı davet linkiyle kendi şifresini belirler.
        user.PasswordHash = hasher.HashPassword(user, Security.NewToken(32));
        return user;
    }

    private async Task EnsureNotLastClinicAdminAsync(User user, CancellationToken ct)
    {
        var others = await db.Users.CountAsync(u => u.ClinicId == user.ClinicId && u.Role == UserRole.ClinicAdmin
                                                     && u.IsActive && u.Id != user.Id, ct);
        if (others == 0) throw new ConflictAppException("user.lastClinicAdmin", "Clinic must have at least one active admin");
    }

    private async Task RevokeTokensAsync(Guid userId, CancellationToken ct)
    {
        var now = clock.UtcNow;
        foreach (var t in await db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAtUtc == null).ToListAsync(ct))
            t.RevokedAtUtc = now;
    }

    private static (int, int) Paging(int page, int pageSize, int max = 100) =>
        (Math.Max(1, page), Math.Clamp(pageSize <= 0 ? 20 : pageSize, 1, max));

    private static ClinicDetail ToDetail(Clinic c) => new(c.Id, c.Name, c.Slug, c.ClinicType, c.Status, c.TimeZoneId, c.DefaultLanguage,
        c.Phone, c.Email, c.Address, c.City, c.District, c.CreatedAtUtc, c.SuspendedAtUtc, c.SuspendReason);
}
