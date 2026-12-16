using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using PlanMi.Application.Abstractions;
using PlanMi.Application.Auth;
using PlanMi.Domain.Entities;

namespace PlanMi.Api.Auth;

public sealed class JwtTokenService(IOptions<JwtOptions> options, IClock clock) : ITokenService
{
    public TimeSpan RefreshTokenLifetime => TimeSpan.FromDays(options.Value.RefreshTokenDays);

    public AccessToken CreateAccessToken(User user, ViewSessionClaims? viewSession = null)
    {
        var o = options.Value;
        var now = clock.UtcNow;
        var expires = now.AddMinutes(viewSession is null ? o.AccessTokenMinutes : o.ViewSessionMinutes);

        var claims = new List<Claim>
        {
            new(PlanMiClaims.Subject, user.Id.ToString()),
            new(PlanMiClaims.Role, user.Role.ToString()),
            new(PlanMiClaims.Name, user.FullName),
            new(PlanMiClaims.Email, user.Email),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
        };
        if (viewSession is not null)
        {
            claims.Add(new(PlanMiClaims.ClinicId, viewSession.ClinicId.ToString()));
            claims.Add(new(PlanMiClaims.ViewMode, viewSession.EditMode ? "edit" : "readonly"));
        }
        else if (user.ClinicId is { } cid)
        {
            claims.Add(new(PlanMiClaims.ClinicId, cid.ToString()));
        }

        var creds = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(o.SigningKey)), SecurityAlgorithms.HmacSha256);
        var jwt = new JwtSecurityToken(o.Issuer, o.Audience, claims, now, expires, creds);
        return new AccessToken(new JwtSecurityTokenHandler().WriteToken(jwt), expires);
    }
}
