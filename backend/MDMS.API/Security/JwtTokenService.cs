using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using MDMS.Domain.Entities;
using Microsoft.IdentityModel.Tokens;

namespace MDMS.API.Security;

public sealed class JwtTokenService(JwtSettings settings) : IJwtTokenService
{
    public (string Token, DateTimeOffset ExpiresAt) CreateToken(User user, TimeSpan? lifetime = null)
    {
        var now = DateTimeOffset.UtcNow;
        var tokenLifetime = lifetime ?? TimeSpan.FromMinutes(settings.ExpiryMinutes);
        if (tokenLifetime <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(lifetime), "Token lifetime must be greater than zero.");
        var expiresAt = now.Add(tokenLifetime);
        var claims = new[]
        {
            new Claim("userId", user.Id.ToString()),
            new Claim("role", user.Role.ToString()),
            new Claim("zoneId", user.ZoneId?.ToString() ?? string.Empty)
        };
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.Secret)),
            SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer: settings.Issuer,
            audience: settings.Audience,
            claims: claims,
            notBefore: now.UtcDateTime,
            expires: expiresAt.UtcDateTime,
            signingCredentials: credentials);

        return (new JwtSecurityTokenHandler().WriteToken(token), expiresAt);
    }
}
