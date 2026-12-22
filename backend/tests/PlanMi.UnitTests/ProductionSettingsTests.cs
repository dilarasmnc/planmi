using Microsoft.Extensions.Configuration;
using PlanMi.Infrastructure;
using PlanMi.Infrastructure.Demo;

namespace PlanMi.UnitTests;

/// <summary>Canlı ortam ayar denetimi ve demo verisi izni (4.4).</summary>
public class ProductionSettingsTests
{
    private static IConfiguration Config(params (string Key, string? Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value))).Build();

    private static readonly (string, string?)[] Good =
    [
        ("Cors:AllowedOrigins", "https://planmi-web.azurestaticapps.net"),
        ("App:PublicWebUrl", "https://planmi-web.azurestaticapps.net"),
        ("Jwt:SigningKey", new string('k', 48)),
    ];

    [Theory]
    [InlineData("Development", false)]
    [InlineData("Testing", false)]
    [InlineData("Production", true)]
    [InlineData("Staging", true)]
    public void Applies_outside_development_and_testing(string env, bool expected) => Assert.Equal(expected, ProductionSettings.Applies(env));

    [Fact]
    public void Real_https_addresses_pass() => Assert.Empty(ProductionSettings.Problems(Config(Good)));

    [Theory]
    [InlineData("Cors:AllowedOrigins", "")]
    [InlineData("Cors:AllowedOrigins", "http://planmi-web.azurestaticapps.net")]
    [InlineData("Cors:AllowedOrigins", "https://planmi-web.azurestaticapps.net,http://localhost:5173")]
    [InlineData("Cors:AllowedOrigins", "https://*.azurestaticapps.net")]
    [InlineData("Cors:AllowedOrigins", "https://planmi-web.azurestaticapps.net/")]
    [InlineData("App:PublicWebUrl", "http://localhost:5173")]
    [InlineData("App:PublicWebUrl", "https://baska-site.example.com")]
    [InlineData("Jwt:SigningKey", "CHANGE_ME_TO_A_LONG_RANDOM_SECRET_AT_LEAST_32_CHARS")]
    [InlineData("Jobs:AllowManualKvkkRun", "true")]
    public void Unsafe_values_are_reported(string key, string value)
    {
        var values = Good.Where(g => g.Item1 != key).Append((key, value)).ToArray();
        Assert.NotEmpty(ProductionSettings.Problems(Config(values)));
    }

    [Fact]
    public void Demo_seed_needs_explicit_flag_and_password_outside_development()
    {
        Assert.Equal(DemoContent.DevPassword, DemoSeedPolicy.ResolvePassword(true, false, null));
        Assert.Throws<InvalidOperationException>(() => DemoSeedPolicy.ResolvePassword(false, false, "Guclu-Sifre-2027"));
        Assert.Throws<InvalidOperationException>(() => DemoSeedPolicy.ResolvePassword(false, true, null));
        Assert.Throws<InvalidOperationException>(() => DemoSeedPolicy.ResolvePassword(false, true, DemoContent.DevPassword));
        Assert.Throws<InvalidOperationException>(() => DemoSeedPolicy.ResolvePassword(false, true, "kisa1"));
        Assert.Equal("Guclu-Sifre-2027", DemoSeedPolicy.ResolvePassword(false, true, "Guclu-Sifre-2027"));
    }
}
