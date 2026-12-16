using PlanMi.Application.Common;

namespace PlanMi.UnitTests;

public class SecurityTests
{
    [Theory]
    [InlineData("kisa1")]
    [InlineData("sadeceharfler")]
    [InlineData("1234567890")]
    public void Weak_passwords_rejected(string pw) =>
        Assert.Throws<ValidationAppException>(() => Security.EnsurePasswordPolicy(pw));

    [Fact]
    public void Strong_password_accepted() => Security.EnsurePasswordPolicy("Guclu-Sifre-2026");

    [Theory]
    [InlineData("ornek-dis", true)]
    [InlineData("dis123", true)]
    [InlineData("Ornek Dis", false)]
    [InlineData("-basta-tire", false)]
    [InlineData("ab", false)]
    [InlineData("admin", false)]
    [InlineData("çağrı-diş", false)]
    public void Slug_rules(string slug, bool valid)
    {
        if (valid) Assert.Equal(slug, Validate.Slug(slug));
        else Assert.Throws<ValidationAppException>(() => Validate.Slug(slug));
    }

    [Fact]
    public void Tokens_are_unique_and_hash_is_deterministic()
    {
        var a = Security.NewToken();
        var b = Security.NewToken();
        Assert.NotEqual(a, b);
        Assert.Equal(Security.Hash(a), Security.Hash(a));
        Assert.NotEqual(a, Security.Hash(a));
    }
}
