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
    IUserBulkService userBulkService) : ControllerBase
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
}
