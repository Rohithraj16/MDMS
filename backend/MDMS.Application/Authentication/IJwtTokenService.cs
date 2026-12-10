namespace MDMS.Application.Authentication;

public interface IJwtTokenService
{
    IssuedJwt CreateToken(
        Guid userId,
        string role,
        Guid? zoneId,
        TimeSpan? lifetime = null,
        int? tokenVersion = null);
}

public sealed record IssuedJwt(string Token, DateTimeOffset ExpiresAtUtc);
