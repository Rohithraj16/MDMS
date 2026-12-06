using System.Security.Claims;
using MDMS.Application.Access;
using MDMS.Domain.Enums;

namespace MDMS.API.Security;

public sealed class HttpCurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => httpContextAccessor.HttpContext?.User;

    public Guid? UserId =>
        Guid.TryParse(Principal?.FindFirstValue("sub"), out var userId) ? userId : null;

    public Role? Role
    {
        get
        {
            var roleClaim = Principal?.FindFirstValue("role");
            if (roleClaim == "EnterpriseAdmin")
            {
                return MDMS.Domain.Enums.Role.Enterprise;
            }

            return Enum.TryParse<Role>(roleClaim, out var role) && Enum.IsDefined(role)
                ? role
                : null;
        }
    }

    public Guid? ZoneId =>
        Guid.TryParse(Principal?.FindFirstValue("zone_id"), out var zoneId) ? zoneId : null;
}
