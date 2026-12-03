using MDMS.Application.Access;
using MDMS.Domain.Enums;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Security;

public static class ZoneAccessGuardExtensions
{
    /// <summary>
    /// In a create/update action, return this result before saving when the requested zone is not allowed.
    /// Example: if (this.ForbidIfOutsideCurrentZone(currentUser, request.ZoneId) is { } forbidden) return forbidden;
    /// </summary>
    public static IActionResult? ForbidIfOutsideCurrentZone(
        this ControllerBase controller,
        ICurrentUser currentUser,
        Guid targetZoneId)
    {
        if (currentUser.Role == Role.ZoneAdmin && currentUser.ZoneId != targetZoneId)
        {
            return controller.StatusCode(StatusCodes.Status403Forbidden);
        }

        return null;
    }
}
