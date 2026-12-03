using System.Security.Claims;
using MDMS.Application.Access;
using MDMS.Domain.Enums;

namespace MDMS.API.Security;

public sealed class HttpCurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => httpContextAccessor.HttpContext?.User;

    public Guid? UserId =>
        Guid.TryParse(Principal?.FindFirstValue("userId"), out var userId) ? userId : null;

    public Role? Role =>
        Enum.TryParse<Role>(Principal?.FindFirstValue("role"), out var role)
            && Enum.IsDefined(role)
                ? role
                : null;

    public Guid? ZoneId =>
        Guid.TryParse(Principal?.FindFirstValue("zoneId"), out var zoneId) ? zoneId : null;
}
