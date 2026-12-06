using MDMS.API.Security;
using MDMS.Application.Access;
using MDMS.Application.Reports;
using MDMS.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Authorize(Policy = AuthorizationPolicies.ZoneAdminOrAbove)]
[Route("api/reports")]
public sealed class ReportsController(
    IReportQueries reportQueries,
    IResourceAccessService resourceAccessService) : ControllerBase
{
    [HttpGet("zone-comparison")]
    [Authorize(Policy = AuthorizationPolicies.EnterpriseAdminOnly)]
    [ProducesResponseType(typeof(IReadOnlyList<ZoneComparisonDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<ZoneComparisonDto>>> GetZoneComparison(
        [FromQuery] ZoneComparisonPeriod? period,
        CancellationToken cancellationToken)
    {
        if (!period.HasValue || !Enum.IsDefined(period.Value))
            return BadRequestProblem("period must be one of: Week, Month, Year.");

        return Ok(await reportQueries.GetZoneComparisonAsync(period.Value, cancellationToken));
    }

    [HttpGet("zone-trend")]
    [ProducesResponseType(typeof(ZoneTrendDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ZoneTrendDto>> GetZoneTrend(
        [FromQuery] Guid? zoneId,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] Guid? meterId,
        CancellationToken cancellationToken)
    {
        if (!zoneId.HasValue)
            return BadRequestProblem("zoneId is required.");
        if (!from.HasValue)
            return BadRequestProblem("from is required.");
        if (!to.HasValue)
            return BadRequestProblem("to is required.");
        if (from.Value > to.Value)
            return BadRequestProblem("from must be on or before to.");
        var access = await resourceAccessService.CheckZoneAsync(zoneId.Value, cancellationToken);
        if (access == ResourceAccessResult.Forbidden)
            return StatusCode(StatusCodes.Status403Forbidden, CreateProblem(
                StatusCodes.Status403Forbidden,
                "Forbidden",
                "You can only view reports for your zone."));
        if (access == ResourceAccessResult.NotFound)
            return NotFound(CreateProblem(
                StatusCodes.Status404NotFound,
                "Zone not found",
                $"No zone exists with id '{zoneId.Value}'."));

        var trend = await reportQueries.GetZoneTrendAsync(
            zoneId.Value,
            from.Value,
            to.Value,
            meterId,
            cancellationToken);
        return trend is null
            ? NotFound(CreateProblem(
                StatusCodes.Status404NotFound,
                "Report not found",
                "The requested zone or meter does not exist."))
            : Ok(trend);
    }

    private BadRequestObjectResult BadRequestProblem(string detail) =>
        BadRequest(CreateProblem(
            StatusCodes.Status400BadRequest,
            "Invalid query parameter",
            detail));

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
