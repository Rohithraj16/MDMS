using MDMS.API.Security;
using MDMS.Application.Access;
using MDMS.Application.Accounts;
using MDMS.Application.Notifications;
using MDMS.Application.Settings;
using MDMS.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Authorize(Policy = AuthorizationPolicies.AnyAuthenticated)]
[Route("api/settings")]
public sealed class SettingsController(
    ISettingsQueries settingsQueries,
    IResourceAccessService resourceAccessService,
    ICurrentUserService currentUser,
    IPasswordWorkflowService passwordWorkflowService,
    IRetentionCleanupService? retentionCleanupService = null) : ControllerBase
{
    [HttpPost("change-password")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ChangePassword(
        [FromBody] ChangePasswordRequest request,
        CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not Guid userId)
            return Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Invalid access token",
                detail: "The access token is invalid.");

        var result = await passwordWorkflowService.ChangePasswordAsync(
            userId,
            request.CurrentPassword,
            request.NewPassword,
            cancellationToken);
        return this.ToActionResult(result, "Password changed successfully.");
    }

    [HttpGet("zone")]
    [Authorize(Policy = AuthorizationPolicies.ZoneAdminOrAbove)]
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
        var access = await resourceAccessService.CheckZoneAsync(zoneId.Value, cancellationToken);
        if (access == ResourceAccessResult.Forbidden)
            return StatusCode(StatusCodes.Status403Forbidden, CreateProblem(
                StatusCodes.Status403Forbidden, "Forbidden", "You can only view settings for your zone."));
        if (access == ResourceAccessResult.NotFound)
            return NotFoundSetting("No settings exist for the requested zone.");

        var settings = await settingsQueries.GetZoneSettingsAsync(zoneId.Value, cancellationToken);
        return settings is null ? NotFoundSetting("No settings exist for the requested zone.") : Ok(settings);
    }

    [HttpPut("zone")]
    [Authorize(Policy = AuthorizationPolicies.ZoneAdminOrAbove)]
    [ProducesResponseType(typeof(ZoneSettingsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ZoneSettingsDto>> UpdateZone(
        [FromBody] UpdateZoneSettingsRequest request,
        [FromQuery] Guid? zoneId,
        CancellationToken cancellationToken)
    {
        var requestedZone = zoneId ?? request.ZoneId;
        if (!TryResolveZoneId(requestedZone, out var targetZoneId, out var errorResult))
            return errorResult!;

        var updated = await settingsQueries.UpdateZoneSettingsAsync(
            targetZoneId,
            request,
            currentUser.UserId,
            cancellationToken);
        return updated is null ? NotFoundSetting("No settings exist for the requested zone.") : Ok(updated);
    }

    [HttpGet("enterprise")]
    [Authorize(Policy = AuthorizationPolicies.EnterpriseAdminOnly)]
    [ProducesResponseType(typeof(EnterpriseSettingsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EnterpriseSettingsDto>> GetEnterprise(CancellationToken cancellationToken)
    {
        var settings = await settingsQueries.GetEnterpriseSettingsAsync(cancellationToken);
        return settings is null ? NotFoundSetting("No enterprise settings are configured.") : Ok(settings);
    }

    [HttpGet("client-policy")]
    [ProducesResponseType(typeof(EnterpriseSettingsDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<EnterpriseSettingsDto>> GetClientPolicy(CancellationToken cancellationToken) =>
        Ok(await settingsQueries.GetClientPolicyAsync(cancellationToken));

    [HttpPost("enterprise/retention-cleanup")]
    [Authorize(Policy = AuthorizationPolicies.EnterpriseAdminOnly)]
    [ProducesResponseType(typeof(RetentionCleanupResult), StatusCodes.Status200OK)]
    public async Task<ActionResult<RetentionCleanupResult>> RunRetentionCleanup(CancellationToken cancellationToken)
    {
        if (retentionCleanupService is null)
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        var result = await retentionCleanupService.RunAsync(currentUser.UserId, cancellationToken);
        return Ok(result);
    }

    [HttpPut("enterprise")]
    [Authorize(Policy = AuthorizationPolicies.EnterpriseAdminOnly)]
    [ProducesResponseType(typeof(EnterpriseSettingsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<EnterpriseSettingsDto>> UpdateEnterprise(
        [FromBody] UpdateEnterpriseSettingsRequest request,
        CancellationToken cancellationToken)
    {
        var updated = await settingsQueries.UpdateEnterpriseSettingsAsync(
            request,
            currentUser.UserId,
            cancellationToken);
        return Ok(updated);
    }

    [HttpGet("notification-preferences")]
    [Authorize(Policy = AuthorizationPolicies.AnyAuthenticated)]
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
        var access = await resourceAccessService.CheckUserAsync(userId.Value, cancellationToken);
        if (access == ResourceAccessResult.Forbidden)
            return StatusCode(StatusCodes.Status403Forbidden, CreateProblem(
                StatusCodes.Status403Forbidden, "Forbidden", "You are not allowed to view these notification preferences."));
        if (access == ResourceAccessResult.NotFound)
            return NotFoundSetting($"No notification preferences exist for user '{userId.Value}'.");

        var preferences = await settingsQueries.GetNotificationPreferencesAsync(userId.Value, cancellationToken);
        return preferences is null
            ? NotFoundSetting($"No notification preferences exist for user '{userId.Value}'.")
            : Ok(preferences);
    }

    [HttpPut("notification-preferences")]
    [Authorize(Policy = AuthorizationPolicies.AnyAuthenticated)]
    [ProducesResponseType(typeof(NotificationPreferencesDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<NotificationPreferencesDto>> UpdateNotificationPreferences(
        [FromBody] UpdateNotificationPreferencesRequest request,
        [FromQuery] Guid? userId,
        CancellationToken cancellationToken)
    {
        if (!TryResolveOwnedUserId(userId, out var targetUserId, out var errorResult))
            return errorResult!;

        var updated = await settingsQueries.UpdateNotificationPreferencesAsync(
            targetUserId,
            request,
            cancellationToken);
        return updated is null
            ? NotFoundSetting($"No notification preferences exist for user '{targetUserId}'.")
            : Ok(updated);
    }

    private bool TryResolveZoneId(Guid? requestedZoneId, out Guid targetZoneId, out ActionResult? errorResult)
    {
        if (currentUser.Role == Role.ZoneAdmin)
        {
            if (!currentUser.ZoneId.HasValue)
            {
                targetZoneId = Guid.Empty;
                errorResult = StatusCode(StatusCodes.Status403Forbidden, CreateProblem(
                    StatusCodes.Status403Forbidden, "Forbidden", "No zone is assigned to your account."));
                return false;
            }

            if (requestedZoneId.HasValue && requestedZoneId.Value != currentUser.ZoneId.Value)
            {
                targetZoneId = Guid.Empty;
                errorResult = StatusCode(StatusCodes.Status403Forbidden, CreateProblem(
                    StatusCodes.Status403Forbidden, "Forbidden", "You can only access settings for your zone."));
                return false;
            }

            targetZoneId = currentUser.ZoneId.Value;
            errorResult = null;
            return true;
        }

        if (!requestedZoneId.HasValue)
        {
            targetZoneId = Guid.Empty;
            errorResult = BadRequestProblem("zoneId is required.");
            return false;
        }

        targetZoneId = requestedZoneId.Value;
        errorResult = null;
        return true;
    }

    private bool TryResolveOwnedUserId(Guid? requestedUserId, out Guid targetUserId, out ActionResult? errorResult)
    {
        if (currentUser.UserId is not Guid actorId)
        {
            targetUserId = Guid.Empty;
            errorResult = Unauthorized();
            return false;
        }

        if (requestedUserId.HasValue && requestedUserId.Value != actorId)
        {
            targetUserId = Guid.Empty;
            errorResult = StatusCode(StatusCodes.Status403Forbidden, CreateProblem(
                StatusCodes.Status403Forbidden, "Forbidden", "You can only access your own notification preferences."));
            return false;
        }

        targetUserId = actorId;
        errorResult = null;
        return true;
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
