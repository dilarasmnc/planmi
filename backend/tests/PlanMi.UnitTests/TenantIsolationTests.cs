using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Common;
using PlanMi.Domain.Common;
using PlanMi.Domain.Enums;
using PlanMi.Infrastructure.Persistence;

namespace PlanMi.UnitTests;

/// <summary>Tenant izolasyonunun DbContext seviyesindeki garantileri (global query filter + yazma koruması).</summary>
public class TenantIsolationTests : IDisposable
{
    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    private static readonly Guid ClinicA = Guid.NewGuid();
    private static readonly Guid ClinicB = Guid.NewGuid();

    public TenantIsolationTests()
    {
        _conn.Open();
        using var ctx = Create(null);
        ctx.Database.EnsureCreated();
        ctx.TenantGuardDisabled = true;
        ctx.Set<ScopedThing>().AddRange(
            new ScopedThing { ClinicId = ClinicA, Name = "A1" },
            new ScopedThing { ClinicId = ClinicA, Name = "A2" },
            new ScopedThing { ClinicId = ClinicB, Name = "B1" });
        ctx.SaveChanges();
    }

    [Fact]
    public void Query_returns_only_current_clinic_rows()
    {
        using var ctx = Create(ClinicA);
        var names = ctx.Set<ScopedThing>().Select(x => x.Name).OrderBy(x => x).ToList();
        Assert.Equal(["A1", "A2"], names);
    }

    [Fact]
    public void Query_without_clinic_context_returns_nothing()
    {
        using var ctx = Create(null);
        Assert.Empty(ctx.Set<ScopedThing>().ToList());
    }

    [Fact]
    public void Find_by_id_of_other_clinic_returns_null()
    {
        Guid bId;
        using (var admin = Create(null)) bId = admin.Set<ScopedThing>().IgnoreQueryFilters().Single(x => x.Name == "B1").Id;
        using var ctx = Create(ClinicA);
        Assert.Null(ctx.Set<ScopedThing>().FirstOrDefault(x => x.Id == bId));
    }

    [Fact]
    public void Insert_without_clinic_id_gets_current_clinic()
    {
        using var ctx = Create(ClinicA);
        var t = new ScopedThing { Name = "A3" };
        ctx.Set<ScopedThing>().Add(t);
        ctx.SaveChanges();
        Assert.Equal(ClinicA, t.ClinicId);
    }

    [Fact]
    public void Insert_for_other_clinic_is_blocked()
    {
        using var ctx = Create(ClinicA);
        ctx.Set<ScopedThing>().Add(new ScopedThing { ClinicId = ClinicB, Name = "evil" });
        var ex = Assert.Throws<ForbiddenAppException>(() => ctx.SaveChanges());
        Assert.Equal("tenant.crossClinicWrite", ex.ErrorCode);
    }

    [Fact]
    public void Moving_row_to_other_clinic_is_blocked()
    {
        using var ctx = Create(ClinicA);
        var row = ctx.Set<ScopedThing>().First();
        row.ClinicId = ClinicB;
        Assert.Throws<ForbiddenAppException>(() => ctx.SaveChanges());
    }

    [Fact]
    public void Write_without_clinic_context_is_blocked()
    {
        using var ctx = Create(null);
        ctx.Set<ScopedThing>().Add(new ScopedThing { ClinicId = ClinicA, Name = "x" });
        Assert.Throws<ForbiddenAppException>(() => ctx.SaveChanges());
    }

    private TestDbContext Create(Guid? clinicId) =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options, new FakeTenant(clinicId));

    public void Dispose() => _conn.Dispose();

    public sealed class ScopedThing : Entity, IClinicScoped
    {
        public Guid ClinicId { get; set; }
        public string Name { get; set; } = "";
    }

    private sealed class TestDbContext(DbContextOptions<AppDbContext> o, ITenantContext t) : AppDbContext(o, t, new SystemClock())
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<ScopedThing>();
            base.OnModelCreating(modelBuilder);
        }
    }

    private sealed class FakeTenant(Guid? clinicId) : ITenantContext
    {
        public Guid? UserId => null;
        public UserRole? Role => null;
        public Guid? ClinicId => clinicId;
        public bool IsSuperAdminViewSession => false;
        public bool IsEditMode => false;
        public string? IpAddress => null;
    }
}
