using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using PlanMi.Application.Abstractions;
using PlanMi.Domain.Enums;

namespace PlanMi.Infrastructure.Persistence;

/// <summary>Yalnızca `dotnet ef` komutları için. Bağlantı dizesi ConnectionStrings__Default'tan okunur.</summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var cs = Environment.GetEnvironmentVariable("ConnectionStrings__Default")
                 ?? "Server=localhost,1433;Database=PlanMi;User Id=sa;Password=Planmi_Dev_Passw0rd!;TrustServerCertificate=True;Encrypt=False";
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(cs).Options;
        return new AppDbContext(options, new NoTenant(), new SystemClock());
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? UserId => null;
        public UserRole? Role => null;
        public Guid? ClinicId => null;
        public bool IsSuperAdminViewSession => false;
        public bool IsEditMode => false;
        public string? IpAddress => null;
    }
}
