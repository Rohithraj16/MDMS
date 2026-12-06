using MDMS.Application.Common;
using MDMS.Application.Access;
using MDMS.Application.Dashboards;
using MDMS.Application.Zones;
using MDMS.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Authorize(Roles = "ZoneAdmin,EnterpriseAdmin")]
[Route("api/[controller]")]
public sealed class ZonesController(
    IZoneQueries zoneQueries,
    IDashboardQueries dashboardQueries,
    ICurrentUser currentUser) : ControllerBase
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
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ZoneDto>> GetById(Guid id, CancellationToken cancellationToken)
    {
        var zone = await zoneQueries.GetByIdAsync(id, cancellationToken);
        if (zone is null)
        {
            var problem = new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Zone not found",
                Detail = $"No zone exists with id '{id}'.",
                Instance = HttpContext.Request.Path
            };
            problem.Extensions["traceId"] = HttpContext.TraceIdentifier;
            return NotFound(problem);
        }

        return Ok(zone);
    }

    [HttpGet("{id:guid}/dashboard")]
    [ProducesResponseType(typeof(ZoneDashboardResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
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

        var zone = await zoneQueries.GetByIdAsync(id, cancellationToken);
        if (zone is null || (currentUser.Role == Role.ZoneAdmin && currentUser.ZoneId != id))
        {
            var problem = CreateProblem(
                StatusCodes.Status404NotFound,
                "Zone not found",
                $"No accessible zone exists with id '{id}'.");
            return NotFound(problem);
        }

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
}
