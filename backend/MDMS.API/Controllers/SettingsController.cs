using MDMS.API.Security;
using MDMS.Application.Access;
using MDMS.Application.Notifications;
using MDMS.Application.Settings;
using MDMS.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Authorize]
[Route("api/settings")]
public sealed class SettingsController(
    ISettingsQueries settingsQueries,
    ICurrentUser currentUser) : ControllerBase
{
    [HttpGet("zone")]
    [Authorize(Roles = "ZoneAdmin,EnterpriseAdmin")]
    [ProducesResponseType(typeof(ZoneSettingsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ZoneSettingsDto>> GetZone(
        [FromQuery] Guid? zoneId,
        CancellationToken cancellationToken)
    {
        if (!zoneId.HasValue)
            return BadRequestProblem("zoneId is required.");
        if (currentUser.Role == Role.ZoneAdmin && currentUser.ZoneId != zoneId.Value)
            return StatusCode(StatusCodes.Status403Forbidden, CreateProblem(
                StatusCodes.Status403Forbidden, "Forbidden", "You can only view settings for your zone."));

        var settings = await settingsQueries.GetZoneSettingsAsync(zoneId.Value, cancellationToken);
        return settings is null ? NotFoundSetting("No settings exist for the requested zone.") : Ok(settings);
    }

    [HttpGet("enterprise")]
    [Authorize(Roles = "EnterpriseAdmin")]
    [ProducesResponseType(typeof(EnterpriseSettingsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EnterpriseSettingsDto>> GetEnterprise(CancellationToken cancellationToken)
    {
        var settings = await settingsQueries.GetEnterpriseSettingsAsync(cancellationToken);
        return settings is null ? NotFoundSetting("No enterprise settings are configured.") : Ok(settings);
    }

    [HttpGet("notification-preferences")]
    [Authorize(Roles = "EndUser,ZoneAdmin,EnterpriseAdmin")]
    [ProducesResponseType(typeof(NotificationPreferencesDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<NotificationPreferencesDto>> GetNotificationPreferences(
        [FromQuery] Guid? userId,
        CancellationToken cancellationToken)
    {
        if (!userId.HasValue)
            return BadRequestProblem("userId is required.");
        if (currentUser.Role == Role.EndUser && currentUser.UserId != userId.Value)
            return StatusCode(StatusCodes.Status403Forbidden, CreateProblem(
                StatusCodes.Status403Forbidden, "Forbidden", "You can only view your own notification preferences."));

        var preferences = await settingsQueries.GetNotificationPreferencesAsync(userId.Value, cancellationToken);
        return preferences is null
            ? NotFoundSetting($"No notification preferences exist for user '{userId.Value}'.")
            : Ok(preferences);
    }

    private BadRequestObjectResult BadRequestProblem(string detail) =>
        BadRequest(CreateProblem(StatusCodes.Status400BadRequest, "Invalid query parameter", detail));

    private NotFoundObjectResult NotFoundSetting(string detail) =>
        NotFound(CreateProblem(StatusCodes.Status404NotFound, "Settings not found", detail));

    private ProblemDetails CreateProblem(int status, string title, string detail)
    {
        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = detail,
            Instance = HttpContext.Request.Path
        };
        problem.Extensions["traceId"] = HttpContext.TraceIdentifier;
        return problem;
    }
}
