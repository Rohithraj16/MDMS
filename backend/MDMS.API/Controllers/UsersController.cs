using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using MDMS.API.Security;
using MDMS.Application.Common;
using MDMS.Application.Access;
using MDMS.Application.Users;
using MDMS.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Authorize(Policy = AuthorizationPolicies.ZoneAdminOrAbove)]
[Route("api/users")]
public sealed class UsersController(
    IUserQueries userQueries,
    IUserBulkService userBulkService,
    IUserAccountManagementService userAccountManagementService,
    ICurrentUser currentUser) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType(typeof(CreatedUserDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(
        [FromBody] CreateUserRequest request,
        CancellationToken cancellationToken)
    {
        var result = await userAccountManagementService.CreateAsync(
            new CreateUserCommand(request.Name, request.Email, request.Role, request.ZoneId),
            currentUser.Role,
            currentUser.UserId,
            currentUser.ZoneId,
            invitedBy: null,
            cancellationToken);
        return result.Outcome switch
        {
            UserAccountManagementOutcome.Success when result.User is not null =>
                StatusCode(StatusCodes.Status201Created, result.User),
            UserAccountManagementOutcome.Forbidden => AccountProblem(StatusCodes.Status403Forbidden, "Forbidden", result.Error),
            UserAccountManagementOutcome.ValidationError => AccountProblem(StatusCodes.Status400BadRequest, "Invalid user request", result.Error),
            UserAccountManagementOutcome.ZoneNotFound => AccountProblem(StatusCodes.Status404NotFound, "Zone not found", result.Error),
            UserAccountManagementOutcome.DuplicateEmail => AccountProblem(StatusCodes.Status409Conflict, "Email already exists", result.Error),
            _ => AccountProblem(StatusCodes.Status400BadRequest, "User creation failed", result.Error)
        };
    }

    [HttpPost("{id:guid}/resend-invite")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ResendInvite(Guid id, CancellationToken cancellationToken)
    {
        var result = await userAccountManagementService.ResendInviteAsync(
            id,
            currentUser.Role,
            currentUser.UserId,
            currentUser.ZoneId,
            invitedBy: null,
            cancellationToken);
        return result.Outcome switch
        {
            UserAccountManagementOutcome.Success => Ok(new { message = "Invitation sent." }),
            UserAccountManagementOutcome.Forbidden => AccountProblem(StatusCodes.Status403Forbidden, "Forbidden", result.Error),
            UserAccountManagementOutcome.UserNotFound => AccountProblem(StatusCodes.Status404NotFound, "User not found", result.Error),
            UserAccountManagementOutcome.PasswordAlreadySet => AccountProblem(StatusCodes.Status409Conflict, "Invite is no longer pending", result.Error),
            _ => AccountProblem(StatusCodes.Status400BadRequest, "Invitation could not be sent", result.Error)
        };
    }

    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<UserListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<UserListItemDto>>> GetPaged(
        [FromQuery] PagedQuery query,
        [FromQuery(Name = "role")] List<Role>? roles,
        [FromQuery] Guid? zoneId,
        [FromQuery] UserStatus? status,
        CancellationToken cancellationToken)
    {
        var result = await userQueries.GetPagedAsync(query, roles, zoneId, status, cancellationToken);
        return Ok(result);
    }

    [HttpGet("status-summary")]
    [Authorize(Policy = AuthorizationPolicies.EnterpriseAdminOnly)]
    [ProducesResponseType(typeof(UserStatusSummaryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<UserStatusSummaryDto>> GetStatusSummary(
        [FromQuery] int? year,
        CancellationToken cancellationToken)
    {
        if (!year.HasValue)
        {
            var problem = new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid query parameter",
                Detail = "year is required.",
                Instance = HttpContext.Request.Path
            };
            problem.Extensions["traceId"] = HttpContext.TraceIdentifier;
            return BadRequest(problem);
        }

        return Ok(await userQueries.GetStatusSummaryAsync(year.Value, cancellationToken));
    }

    [HttpPost("bulk-deactivate")]
    [ProducesResponseType(typeof(BulkDeactivateUsersResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<BulkDeactivateUsersResult>> BulkDeactivate(
        [FromBody] BulkDeactivateUsersRequest request,
        CancellationToken cancellationToken)
    {
        return Ok(await userBulkService.BulkDeactivateAsync(request, cancellationToken));
    }

    [HttpPost("bulk-activate")]
    [ProducesResponseType(typeof(BulkDeactivateUsersResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<BulkDeactivateUsersResult>> BulkActivate(
        [FromBody] BulkDeactivateUsersRequest request,
        CancellationToken cancellationToken)
    {
        return Ok(await userBulkService.BulkActivateAsync(request, cancellationToken));
    }

    [HttpPatch("{id:guid}/status")]
    [ProducesResponseType(typeof(UserListItemDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UserListItemDto>> UpdateStatus(
        Guid id,
        [FromBody] UpdateUserStatusRequest request,
        CancellationToken cancellationToken)
    {
        var result = await userBulkService.UpdateStatusAsync(id, request.Status, cancellationToken);
        return result.Outcome switch
        {
            UserStatusMutationOutcome.Success when result.User is not null => Ok(result.User),
            UserStatusMutationOutcome.NotFound => NotFound(CreateProblem(
                StatusCodes.Status404NotFound,
                "User not found",
                result.Error ?? $"No user exists with id '{id}'.")),
            UserStatusMutationOutcome.Forbidden => StatusCode(
                StatusCodes.Status403Forbidden,
                CreateProblem(
                    StatusCodes.Status403Forbidden,
                    "Forbidden",
                    result.Error ?? "You are not allowed to modify this user account.")),
            _ => BadRequest(CreateProblem(
                StatusCodes.Status400BadRequest,
                "Invalid user status update",
                result.Error ?? "The requested user status update is invalid."))
        };
    }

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

    private ObjectResult AccountProblem(int status, string title, string? detail)
    {
        var problem = CreateProblem(status, title, detail ?? "The user account operation could not be completed.");
        return StatusCode(status, problem);
    }
}

public sealed record CreateUserRequest(
    [param: Required, StringLength(200, MinimumLength = 1), RegularExpression(@".*\S.*")] string Name,
    [param: Required, EmailAddress, StringLength(256)] string Email,
    [param: Required, RegularExpression("^(EndUser|ZoneAdmin)$")] string Role,
    [param: Required] Guid ZoneId);

public sealed class UpdateUserStatusRequest
{
    [EnumDataType(typeof(UserStatus))]
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public UserStatus Status { get; init; }
}
