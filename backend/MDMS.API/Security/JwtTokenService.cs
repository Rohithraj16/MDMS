using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using MDMS.Application.Authentication;
using Microsoft.IdentityModel.Tokens;

namespace MDMS.API.Security;

public sealed class JwtTokenService(JwtSettings settings, TimeProvider timeProvider) : IJwtTokenService
{
    private static readonly HashSet<string> SupportedRoles =
        ["EnterpriseAdmin", "ZoneAdmin", "EndUser"];

    public IssuedJwt CreateToken(
        Guid userId,
        string role,
        Guid? zoneId,
        TimeSpan? lifetime = null,
        int? tokenVersion = null)
    {
        if (!SupportedRoles.Contains(role))
        {
            throw new ArgumentOutOfRangeException(nameof(role), "The role is not supported for JWT authentication.");
        }

        if (role == "ZoneAdmin" && !zoneId.HasValue)
        {
            throw new ArgumentException("Zone administrators must have an assigned zone.", nameof(zoneId));
        }

        var now = timeProvider.GetUtcNow();
        var tokenLifetime = lifetime ?? TimeSpan.FromMinutes(settings.AccessTokenMinutes);
        if (tokenLifetime <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(lifetime), "Token lifetime must be greater than zero.");
        var expiresAtUtc = now.Add(tokenLifetime);
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new("role", role),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N"))
        };
        if (role == "ZoneAdmin")
        {
            claims.Add(new Claim("zone_id", zoneId!.Value.ToString()));
        }
        if (tokenVersion.HasValue)
        {
            claims.Add(new Claim("ver", tokenVersion.Value.ToString(CultureInfo.InvariantCulture)));
        }

        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.Key)),
            SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: settings.Issuer,
            audience: settings.Audience,
            claims: claims,
            notBefore: now.UtcDateTime,
            expires: expiresAtUtc.UtcDateTime,
            signingCredentials: credentials);

        return new IssuedJwt(new JwtSecurityTokenHandler().WriteToken(token), expiresAtUtc);
    }
}
