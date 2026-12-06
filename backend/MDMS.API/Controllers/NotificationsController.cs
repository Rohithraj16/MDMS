using MDMS.API.Security;
using MDMS.Application.Access;
using MDMS.Application.Common;
using MDMS.Application.Notifications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Authorize(Policy = AuthorizationPolicies.AnyAuthenticated)]
[Route("api/notifications")]
public sealed class NotificationsController(
    INotificationQueries notificationQueries,
    IResourceAccessService resourceAccessService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<NotificationDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResult<NotificationDto>>> GetPaged(
        [FromQuery] Guid? userId,
        [FromQuery] bool? isRead,
        [FromQuery] PagedQuery query,
        CancellationToken cancellationToken)
    {
        if (!userId.HasValue)
            return BadRequestProblem("userId is required.");
        var access = await resourceAccessService.CheckUserAsync(userId.Value, cancellationToken);
        if (access == ResourceAccessResult.Forbidden)
            return StatusCode(StatusCodes.Status403Forbidden, CreateProblem(
                StatusCodes.Status403Forbidden, "Forbidden", "You are not allowed to view these notifications."));
        if (access == ResourceAccessResult.NotFound)
            return NotFoundUserProblem(userId.Value);

        var result = await notificationQueries.GetPagedAsync(userId.Value, query, isRead, cancellationToken);
        return result is null ? NotFoundUserProblem(userId.Value) : Ok(result);
    }

    [HttpGet("unread-count")]
    [ProducesResponseType(typeof(int), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<int>> GetUnreadCount(
        [FromQuery] Guid? userId,
        CancellationToken cancellationToken)
    {
        if (!userId.HasValue)
            return BadRequestProblem("userId is required.");
        var access = await resourceAccessService.CheckUserAsync(userId.Value, cancellationToken);
        if (access == ResourceAccessResult.Forbidden)
            return StatusCode(StatusCodes.Status403Forbidden, CreateProblem(
                StatusCodes.Status403Forbidden, "Forbidden", "You are not allowed to view these notifications."));
        if (access == ResourceAccessResult.NotFound)
            return NotFoundUserProblem(userId.Value);

        var count = await notificationQueries.GetUnreadCountAsync(userId.Value, cancellationToken);
        return count.HasValue ? Ok(count.Value) : NotFoundUserProblem(userId.Value);
    }

    private BadRequestObjectResult BadRequestProblem(string detail) =>
        BadRequest(CreateProblem(StatusCodes.Status400BadRequest, "Invalid query parameter", detail));

    private NotFoundObjectResult NotFoundUserProblem(Guid userId) =>
        NotFound(CreateProblem(StatusCodes.Status404NotFound, "User not found", $"No user exists with id '{userId}'."));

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
