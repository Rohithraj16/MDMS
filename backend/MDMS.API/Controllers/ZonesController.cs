using MDMS.Application.Common;
using MDMS.API.Security;
using MDMS.Application.Access;
using MDMS.Application.Dashboards;
using MDMS.Application.Zones;
using MDMS.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Authorize(Policy = AuthorizationPolicies.ZoneAdminOrAbove)]
[Route("api/[controller]")]
public sealed class ZonesController(
    IZoneQueries zoneQueries,
    IDashboardQueries dashboardQueries,
    IResourceAccessService resourceAccessService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<ZoneDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<ZoneDto>>> GetPaged(
        [FromQuery] PagedQuery query,
        [FromQuery] ZoneStatus? status,
        CancellationToken cancellationToken)
    {
        var result = await zoneQueries.GetPagedAsync(query, status, cancellationToken);
        return Ok(result);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(ZoneDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ZoneDto>> GetById(Guid id, CancellationToken cancellationToken)
    {
        var access = await resourceAccessService.CheckZoneAsync(id, cancellationToken);
        if (access == ResourceAccessResult.NotFound) return NotFound(CreateNotFoundProblem(id));
        if (access == ResourceAccessResult.Forbidden) return Forbid();

        var zone = await zoneQueries.GetByIdAsync(id, cancellationToken);
        if (zone is null) return NotFound(CreateNotFoundProblem(id));

        return Ok(zone);
    }

    [HttpGet("{id:guid}/dashboard")]
    [ProducesResponseType(typeof(ZoneDashboardResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ZoneDashboardResponseDto>> GetDashboard(
        Guid id,
        [FromQuery] string? period,
        CancellationToken cancellationToken)
    {
        var parsedPeriod = string.IsNullOrWhiteSpace(period) ? "weekly" : period.ToLowerInvariant();
        if (parsedPeriod is not ("weekly" or "monthly"))
        {
            return BadRequest(CreateProblem(
                StatusCodes.Status400BadRequest,
                "Invalid query parameter",
                "period must be either 'weekly' or 'monthly'."));
        }

        var access = await resourceAccessService.CheckZoneAsync(id, cancellationToken);
        if (access == ResourceAccessResult.NotFound) return NotFound(CreateNotFoundProblem(id));
        if (access == ResourceAccessResult.Forbidden) return Forbid();

        var zone = await zoneQueries.GetByIdAsync(id, cancellationToken);
        if (zone is null) return NotFound(CreateNotFoundProblem(id));

        var dashboard = await dashboardQueries.GetZoneAsync(id, cancellationToken);
        var range = parsedPeriod == "weekly" ? ConsumptionRange.Week : ConsumptionRange.Month;
        var consumption = await dashboardQueries.GetConsumptionAsync(
            ConsumptionScope.Zone,
            id,
            range,
            cancellationToken);
        if (dashboard is null || consumption is null)
        {
            return NotFound(CreateProblem(
                StatusCodes.Status404NotFound,
                "Zone dashboard not found",
                $"No dashboard data exists for zone '{id}'."));
        }

        return Ok(new ZoneDashboardResponseDto(
            zone.Id,
            zone.Name,
            dashboard.ActiveMeterCount,
            dashboard.AverageDailyConsumptionPerActiveMeterKwh,
            dashboard.PendingAlertCount,
            parsedPeriod,
            null,
            consumption.Select(point =>
                new ZoneDashboardConsumptionPointDto(point.Label, point.ValueKwh)).ToArray()));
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

    private NotFoundObjectResult CreateNotFoundProblem(Guid id) =>
        NotFound(CreateProblem(
            StatusCodes.Status404NotFound,
            "Zone not found",
            $"No zone exists with id '{id}'."));
}
