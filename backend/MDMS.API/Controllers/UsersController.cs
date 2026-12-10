using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using MDMS.API.Security;
using MDMS.Application.Common;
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
    IAdminUserService? adminUserService = null) : ControllerBase
{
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

    [HttpPost("admins")]
    [Authorize(Policy = AuthorizationPolicies.EnterpriseAdminOnly)]
    [ProducesResponseType(typeof(UserListItemDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<UserListItemDto>> CreateAdmin(
        [FromBody] CreateAdminHttpRequest request,
        CancellationToken cancellationToken)
    {
        if (adminUserService is null)
            return StatusCode(StatusCodes.Status501NotImplemented, CreateProblem(StatusCodes.Status501NotImplemented, "Not configured", "Admin creation service is unavailable."));

        var result = await adminUserService.CreateAdminAsync(
            new CreateAdminCommand(
                request.Name,
                request.Email,
                request.Phone,
                request.Role,
                request.ZoneId,
                request.Password),
            cancellationToken);

        return result.Outcome switch
        {
            AdminCreateOutcome.Success when result.User is not null => StatusCode(StatusCodes.Status201Created, result.User),
            AdminCreateOutcome.Forbidden => StatusCode(StatusCodes.Status403Forbidden, CreateProblem(
                StatusCodes.Status403Forbidden, "Forbidden", result.ErrorMessage ?? "Only Enterprise Admins can create admin accounts.")),
            AdminCreateOutcome.ZoneNotFound => NotFound(CreateProblem(
                StatusCodes.Status404NotFound, "Zone not found", result.ErrorMessage ?? "Selected zone does not exist.")),
            AdminCreateOutcome.EmailAlreadyInUse => Conflict(CreateProblem(
                StatusCodes.Status409Conflict, "Conflict", result.ErrorMessage ?? "An account with this email address already exists.")),
            _ => BadRequest(new ValidationProblemDetails(
                result.FieldErrors?.ToDictionary(pair => pair.Key, pair => pair.Value) ?? new Dictionary<string, string[]>())
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Validation failed",
                Detail = result.ErrorMessage ?? "Invalid admin account details.",
                Instance = HttpContext.Request.Path
            })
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
}

public sealed class UpdateUserStatusRequest
{
    [EnumDataType(typeof(UserStatus))]
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public UserStatus Status { get; init; }
}

public sealed class CreateAdminHttpRequest
{
    public string Name { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string Phone { get; init; } = string.Empty;
    [EnumDataType(typeof(Role))]
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public Role Role { get; init; }
    public Guid? ZoneId { get; init; }
    public string Password { get; init; } = string.Empty;
}
