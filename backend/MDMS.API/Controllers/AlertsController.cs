using MDMS.API.Security;
using MDMS.Application.Alerts;
using MDMS.Application.Common;
using MDMS.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Authorize(Policy = AuthorizationPolicies.ZoneAdminOrAbove)]
[Route("api/alerts")]
public sealed class AlertsController(IAlertQueries alertQueries) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<AlertDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<AlertDto>>> GetPaged(
        [FromQuery] PagedQuery query,
        [FromQuery] Guid? zoneId,
        [FromQuery] AlertSeverity? severity,
        [FromQuery] AlertStatus? status,
        CancellationToken cancellationToken)
    {
        return Ok(await alertQueries.GetPagedAsync(query, zoneId, severity, status, cancellationToken));
    }

    [HttpGet("summary")]
    [ProducesResponseType(typeof(AlertSummaryDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<AlertSummaryDto>> GetSummary(
        [FromQuery] Guid? zoneId,
        CancellationToken cancellationToken)
    {
        return Ok(await alertQueries.GetSummaryAsync(zoneId, cancellationToken));
    }
}
