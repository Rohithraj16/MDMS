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

    [HttpPatch("{id:guid}/status")]
    [ProducesResponseType(typeof(AlertDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AlertDto>> UpdateStatus(
        Guid id,
        [FromBody] UpdateAlertStatusRequest request,
        CancellationToken cancellationToken)
    {
        var result = await alertQueries.UpdateStatusAsync(id, request.Status, request.Note, cancellationToken);
        return result.Outcome switch
        {
            AlertUpdateOutcome.Success => Ok(result.Alert),
            AlertUpdateOutcome.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Title = "Forbidden",
                Detail = "You can only update alerts in your assigned zone.",
                Instance = HttpContext.Request.Path
            }),
            _ => NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Alert not found",
                Detail = $"No alert exists with id '{id}'.",
                Instance = HttpContext.Request.Path
            })
        };
    }
}
