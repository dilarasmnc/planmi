using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PlanMi.Infrastructure.Notifications;

namespace PlanMi.UnitTests;

public class EmailOptionsValidatorTests
{
    private static ValidateOptionsResult Validate(string? user, string? pass) =>
        new EmailOptionsValidator().Validate(null, new EmailOptions
        {
            Smtp = new EmailOptions.SmtpOptions { Host = "smtp.example.com", Port = 587, Username = user, Password = pass }
        });

    [Theory]
    [InlineData(null, null)]       // Mailpit: kimlik doğrulama yok
    [InlineData("", null)]
    [InlineData("  ", "")]
    [InlineData("apikey", "secret")]
    public void Valid_combinations_pass(string? user, string? pass) =>
        Assert.True(Validate(user, pass).Succeeded);

    [Theory]
    [InlineData("apikey", null)]
    [InlineData("apikey", "")]
    public void Username_without_password_fails_with_clear_message(string user, string? pass)
    {
        var r = Validate(user, pass);
        Assert.True(r.Failed);
        Assert.Contains("Email__Smtp__Password", r.FailureMessage);
    }

    [Fact]
    public void Missing_password_stops_startup_validation()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Email:Smtp:Host"] = "smtp.example.com",
            ["Email:Smtp:Username"] = "apikey",
        }).Build();
        var services = new ServiceCollection();
        services.AddOptions<EmailOptions>().Bind(config.GetSection("Email")).ValidateOnStart();
        services.AddSingleton<IValidateOptions<EmailOptions>, EmailOptionsValidator>();
        using var sp = services.BuildServiceProvider();
        var ex = Assert.Throws<OptionsValidationException>(() => sp.GetRequiredService<IOptions<EmailOptions>>().Value);
        Assert.Contains("Email__Smtp__Password", ex.Message);
    }
}
