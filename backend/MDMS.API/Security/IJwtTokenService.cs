using MDMS.Domain.Entities;

namespace MDMS.API.Security;

public interface IJwtTokenService
{
    (string Token, DateTimeOffset ExpiresAt) CreateToken(User user, TimeSpan? lifetime = null);
}
