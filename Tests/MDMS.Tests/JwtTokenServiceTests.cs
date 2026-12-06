using System.IdentityModel.Tokens.Jwt;
using System.Text;
using MDMS.API.Security;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace MDMS.Tests;

public sealed class JwtTokenServiceTests
{
    private static readonly JwtSettings Settings = new()
    {
        Key = "test-signing-key-with-at-least-thirty-two-characters",
        Issuer = "mdms-tests",
        Audience = "mdms-test-client",
        AccessTokenMinutes = 30
    };

    [Fact]
    public void CreateToken_ContainsOnlySafeClaimsAndZoneIdForZoneAdmins()
    {
        var userId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var issuedToken = new JwtTokenService(Settings, TimeProvider.System)
            .CreateToken(userId, "ZoneAdmin", zoneId);
        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        var jwt = handler.ReadJwtToken(issuedToken.Token);

        Assert.Equal(userId.ToString(), jwt.Claims.Single(claim => claim.Type == "sub").Value);
        Assert.Equal("ZoneAdmin", jwt.Claims.Single(claim => claim.Type == "role").Value);
        Assert.Equal(zoneId.ToString(), jwt.Claims.Single(claim => claim.Type == "zone_id").Value);
        Assert.Single(jwt.Claims, claim => claim.Type == "jti");
        Assert.Equal(Settings.Issuer, jwt.Issuer);
        Assert.Equal(Settings.Audience, Assert.Single(jwt.Audiences));
        var allowedClaimTypes = new HashSet<string>
        {
            "iss", "aud", "exp", "nbf", "sub", "role", "jti", "zone_id"
        };
        Assert.All(jwt.Claims, claim => Assert.Contains(claim.Type, allowedClaimTypes));

        var principal = handler.ValidateToken(
            issuedToken.Token,
            new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = Settings.Issuer,
                ValidateAudience = true,
                ValidAudience = Settings.Audience,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Settings.Key)),
                ValidateLifetime = true,
                ClockSkew = TimeSpan.Zero
            },
            out _);

        Assert.Equal(userId.ToString(), principal.FindFirst("sub")?.Value);
    }

    [Fact]
    public void CreateToken_OmitsZoneIdForOtherRoles()
    {
        var issuedToken = new JwtTokenService(Settings, TimeProvider.System)
            .CreateToken(Guid.NewGuid(), "EndUser", Guid.NewGuid());
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(issuedToken.Token);

        Assert.DoesNotContain(jwt.Claims, claim => claim.Type == "zone_id");
    }
}
