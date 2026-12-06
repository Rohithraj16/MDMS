using MDMS.API.Security;
using MDMS.Application.AuditLogs;
using MDMS.Application.Common;
using MDMS.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Authorize(Policy = AuthorizationPolicies.ZoneAdminOrAbove)]
[Route("api/audit-logs")]
public sealed class AuditLogsController(IAuditLogQueries auditLogQueries) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<AuditLogDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<AuditLogDto>>> GetPaged(
        [FromQuery] PagedQuery query,
        [FromQuery] Guid? userId,
        [FromQuery] AuditLogStatus? status,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        CancellationToken cancellationToken)
    {
        return Ok(await auditLogQueries.GetPagedAsync(
            query, userId, status, from, to, cancellationToken));
    }
}
