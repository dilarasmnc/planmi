using PlanMi.Infrastructure.Persistence;

namespace PlanMi.UnitTests;

public class SuperAdminSeedPolicyTests
{
    [Fact]
    public void Development_falls_back_to_dev_account()
    {
        var s = SuperAdminSeedPolicy.Resolve(isDevelopment: true, null, null, null);
        Assert.Equal(SuperAdminSeedPolicy.DevEmail, s.Email);
        Assert.Equal(SuperAdminSeedPolicy.DevPassword, s.Password);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("root@devora.com.tr", null)]
    [InlineData(null, "Guclu-Sifre-2026")]
    public void Production_requires_both_env_values(string? email, string? password) =>
        Assert.Throws<InvalidOperationException>(() => SuperAdminSeedPolicy.Resolve(false, email, password, null));

    [Fact]
    public void Production_rejects_dev_password() =>
        Assert.Throws<InvalidOperationException>(() =>
            SuperAdminSeedPolicy.Resolve(false, "root@devora.com.tr", SuperAdminSeedPolicy.DevPassword, null));

    [Fact]
    public void Production_rejects_dev_email() =>
        Assert.Throws<InvalidOperationException>(() =>
            SuperAdminSeedPolicy.Resolve(false, "ADMIN@planmi.local", "Guclu-Sifre-2026", null));

    [Fact]
    public void Production_rejects_weak_password() =>
        Assert.Throws<InvalidOperationException>(() => SuperAdminSeedPolicy.Resolve(false, "root@devora.com.tr", "kisa", null));

    [Fact]
    public void Production_accepts_strong_custom_credentials()
    {
        var s = SuperAdminSeedPolicy.Resolve(false, " root@devora.com.tr ", "Guclu-Sifre-2026", "Devora");
        Assert.Equal("root@devora.com.tr", s.Email);
        Assert.Equal("Devora", s.Name);
    }
}
