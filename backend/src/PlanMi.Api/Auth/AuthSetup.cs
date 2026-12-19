using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;
using PlanMi.Application.Auth;
using PlanMi.Domain.Enums;

namespace PlanMi.Api.Auth;

public static class AuthSetup
{
    public static IServiceCollection AddPlanMiAuth(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<JwtOptions>(config.GetSection("Jwt"));
        var jwt = config.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
        if (string.IsNullOrWhiteSpace(jwt.SigningKey) || jwt.SigningKey.Length < 32)
            throw new InvalidOperationException("Jwt__SigningKey en az 32 karakter olmalı.");

        services.AddSingleton<ITokenService, JwtTokenService>();
        services.AddHttpContextAccessor();
        services.AddScoped<HttpTenantContext>();
        services.AddScoped<Application.Abstractions.ITenantContext>(sp => sp.GetRequiredService<HttpTenantContext>());
        services.AddScoped<Application.Abstractions.IPublicClinicScope>(sp => sp.GetRequiredService<HttpTenantContext>());

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
        {
            o.MapInboundClaims = false;
            o.TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = jwt.Issuer,
                ValidAudience = jwt.Audience,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
                ValidateIssuerSigningKey = true,
                ClockSkew = TimeSpan.FromSeconds(30),
                NameClaimType = PlanMiClaims.Name,
                RoleClaimType = PlanMiClaims.Role,
            };
        });

        services.AddAuthorization(o =>
        {
            o.AddPolicy(Policies.SuperAdmin, p => p.RequireAuthenticatedUser().RequireAssertion(c =>
                HasRole(c.User, UserRole.SuperAdmin) && !IsViewSession(c.User)));

            o.AddPolicy(Policies.ClinicStaff, p => p.RequireAuthenticatedUser().RequireAssertion(c =>
                HasClinic(c.User) && (HasRole(c.User, UserRole.ClinicAdmin, UserRole.Dentist, UserRole.Receptionist) || IsSuperAdminView(c.User))));

            o.AddPolicy(Policies.ClinicAdmin, p => p.RequireAuthenticatedUser().RequireAssertion(c =>
                HasClinic(c.User) && (HasRole(c.User, UserRole.ClinicAdmin) || IsSuperAdminView(c.User))));

            o.AddPolicy(Policies.FrontDesk, p => p.RequireAuthenticatedUser().RequireAssertion(c =>
                HasClinic(c.User) && (HasRole(c.User, UserRole.ClinicAdmin, UserRole.Receptionist) || IsSuperAdminView(c.User))));

            o.FallbackPolicy = null; // public uçlar [AllowAnonymous] gerektirmesin; korumalı controller'lar policy belirtir.
        });
        return services;
    }

    private static bool HasRole(ClaimsPrincipal u, params UserRole[] roles) =>
        Enum.TryParse<UserRole>(u.FindFirst(PlanMiClaims.Role)?.Value, out var r) && roles.Contains(r);
    private static bool HasClinic(ClaimsPrincipal u) => Guid.TryParse(u.FindFirst(PlanMiClaims.ClinicId)?.Value, out _);
    private static bool IsViewSession(ClaimsPrincipal u) => u.FindFirst(PlanMiClaims.ViewMode) is not null;
    private static bool IsSuperAdminView(ClaimsPrincipal u) => HasRole(u, UserRole.SuperAdmin) && IsViewSession(u);
}
