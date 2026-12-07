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
    ICurrentUserService currentUser,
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

        var targetUserId = userId.Value;

        var result = await notificationQueries.GetPagedAsync(targetUserId, query, isRead, cancellationToken);
        return result is null ? NotFoundUserProblem(targetUserId) : Ok(result);
    }

    [HttpGet("latest")]
    [ProducesResponseType(typeof(IReadOnlyList<NotificationDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<NotificationDto>>> GetLatest(
        [FromQuery] Guid? userId,
        [FromQuery] int count = 5,
        CancellationToken cancellationToken = default)
    {
        if (!TryResolveOwnedUserId(userId, out var targetUserId, out var errorResult))
            return errorResult!;

        var result = await notificationQueries.GetLatestAsync(targetUserId, count, cancellationToken);
        return result is null ? NotFoundUserProblem(targetUserId) : Ok(result);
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

        var targetUserId = userId.Value;

        var count = await notificationQueries.GetUnreadCountAsync(targetUserId, cancellationToken);
        return count.HasValue ? Ok(count.Value) : NotFoundUserProblem(targetUserId);
    }

    [HttpPost("{id:guid}/read")]
    [HttpPatch("{id:guid}/read")]
    [ProducesResponseType(typeof(NotificationDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<NotificationDto>> MarkAsRead(Guid id, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not Guid actorId)
            return Unauthorized();

        var result = await notificationQueries.MarkAsReadAsync(id, actorId, cancellationToken);
        return result.Status switch
        {
            NotificationMarkReadStatus.Success => Ok(result.Notification),
            NotificationMarkReadStatus.Forbidden => StatusCode(StatusCodes.Status403Forbidden, CreateProblem(
                StatusCodes.Status403Forbidden, "Forbidden", "You can only update your own notifications.")),
            _ => NotFound(CreateProblem(StatusCodes.Status404NotFound, "Notification not found", $"No notification exists with id '{id}'."))
        };
    }

    [HttpPost("read-all")]
    [HttpPatch("read-all")]
    [ProducesResponseType(typeof(MarkAllNotificationsReadDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<MarkAllNotificationsReadDto>> MarkAllAsRead(CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not Guid actorId)
            return Unauthorized();

        var count = await notificationQueries.MarkAllAsReadAsync(actorId, cancellationToken);
        return Ok(new MarkAllNotificationsReadDto(count));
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
                StatusCodes.Status403Forbidden, "Forbidden", "You can only view your own notifications."));
            return false;
        }

        targetUserId = actorId;
        errorResult = null;
        return true;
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
