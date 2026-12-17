using Microsoft.EntityFrameworkCore;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Common;
using PlanMi.Domain.Enums;

namespace PlanMi.Application.Clinics;

/// <summary>
/// Klinik panelinde "kim neyi yapabilir" kuralları tek yerde.
/// - Yönetici (ve görüntüleme oturumundaki süper admin): her şey
/// - Sekreter: randevu ve acil bloklar; kaynakları okur
/// - Hekim: kendi çalışma saatlerini, molalarını ve izinlerini düzenler; kaynakları okur
/// </summary>
public sealed class ClinicAccess(ITenantContext tenant, IAppDbContext db)
{
    private Guid? _dentistId;
    private bool _dentistResolved;

    public Guid ClinicId => tenant.ClinicId ?? throw new ForbiddenAppException("tenant.noClinic");
    public Guid? UserId => tenant.UserId;
    public bool IsAdmin => tenant.Role == UserRole.ClinicAdmin || tenant.IsSuperAdminViewSession;
    public bool IsFrontDesk => IsAdmin || tenant.Role == UserRole.Receptionist;
    public bool IsSuperAdminViewSession => tenant.IsSuperAdminViewSession;
    public bool IsDentist => tenant.Role == UserRole.Dentist;

    /// <summary>Giriş yapan kullanıcı hekimse bağlı hekim profilinin Id'si.</summary>
    public async Task<Guid?> CurrentDentistIdAsync(CancellationToken ct)
    {
        if (_dentistResolved) return _dentistId;
        _dentistResolved = true;
        if (IsDentist && tenant.UserId is { } uid)
            _dentistId = await db.Dentists.Where(d => d.UserId == uid).Select(d => (Guid?)d.Id).FirstOrDefaultAsync(ct);
        return _dentistId;
    }

    public void EnsureAdmin()
    {
        if (!IsAdmin) throw new ForbiddenAppException();
    }

    public void EnsureFrontDesk()
    {
        if (!IsFrontDesk) throw new ForbiddenAppException();
    }

    /// <summary>Yönetici her hekimin, hekim yalnızca kendi müsaitliğini düzenler.</summary>
    public async Task EnsureCanEditDentistAvailabilityAsync(Guid dentistId, CancellationToken ct)
    {
        if (IsAdmin) return;
        if (IsDentist && await CurrentDentistIdAsync(ct) == dentistId) return;
        throw new ForbiddenAppException("dentist.notOwnSchedule");
    }
}
