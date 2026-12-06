using MDMS.Application.Common;
using MDMS.Application.Access;
using MDMS.Application.Dashboards;
using MDMS.Application.Zones;
using MDMS.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Authorize(Roles = "ZoneAdmin,Enterprise")]
[Route("api/[controller]")]
public sealed class ZonesController(
    IZoneQueries zoneQueries,
    IZoneService zoneService,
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

    [HttpGet("summary")]
    [ProducesResponseType(typeof(ZoneSummaryDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<ZoneSummaryDto>> GetSummary(CancellationToken cancellationToken)
    {
        return Ok(await zoneQueries.GetSummaryAsync(cancellationToken));
    }

    [HttpPost]
    [Authorize(Roles = "Enterprise")]
    [ProducesResponseType(typeof(ZoneDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ZoneDto>> Create(
        [FromBody] CreateZoneRequest request,
        CancellationToken cancellationToken)
    {
        var result = await zoneService.CreateAsync(request, cancellationToken);
        return ToMutationActionResult(result, created: true);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = "Enterprise")]
    [ProducesResponseType(typeof(ZoneDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ZoneDto>> Update(
        Guid id,
        [FromBody] UpdateZoneRequest request,
        CancellationToken cancellationToken)
    {
        var result = await zoneService.UpdateAsync(id, request, cancellationToken);
        return ToMutationActionResult(result, created: false);
    }

    [HttpPatch("{id:guid}/status")]
    [Authorize(Roles = "Enterprise")]
    [ProducesResponseType(typeof(ZoneDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ZoneDto>> UpdateStatus(
        Guid id,
        [FromBody] UpdateZoneStatusRequest request,
        CancellationToken cancellationToken)
    {
        var result = await zoneService.UpdateStatusAsync(id, request.Status, cancellationToken);
        return ToMutationActionResult(result, created: false);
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

        var dataThrough = await dashboardQueries.GetZoneDataThroughAsync(id, cancellationToken);

        return Ok(new ZoneDashboardResponseDto(
            zone.Id,
            zone.Name,
            dashboard.ActiveMeterCount,
            dashboard.AverageDailyConsumptionPerActiveMeterKwh,
            dashboard.PendingAlertCount,
            parsedPeriod,
            dataThrough,
            consumption.Select(point =>
                new ZoneDashboardConsumptionPointDto(point.Label, point.ValueKwh)).ToArray()));
    }

    private ActionResult<ZoneDto> ToMutationActionResult(ZoneMutationResult result, bool created)
    {
        switch (result.Outcome)
        {
            case ZoneMutationOutcome.Success:
                return created
                    ? CreatedAtAction(nameof(GetById), new { id = result.Zone!.Id }, result.Zone)
                    : Ok(result.Zone);
            case ZoneMutationOutcome.NotFound:
                return NotFound(CreateProblem(StatusCodes.Status404NotFound, "Zone not found", result.ErrorMessage ?? "Zone was not found."));
            case ZoneMutationOutcome.Forbidden:
                return StatusCode(StatusCodes.Status403Forbidden, CreateProblem(StatusCodes.Status403Forbidden, "Forbidden", result.ErrorMessage ?? "Access denied."));
            case ZoneMutationOutcome.Conflict:
                return Conflict(CreateProblem(StatusCodes.Status409Conflict, "Conflict", result.ErrorMessage ?? "Zone already exists."));
            default:
            {
                var fieldErrors = result.FieldErrors?.ToDictionary(pair => pair.Key, pair => pair.Value)
                    ?? new Dictionary<string, string[]>();
                var validationProblem = new ValidationProblemDetails(fieldErrors)
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "Validation failed",
                    Detail = result.ErrorMessage ?? "One or more zone fields are invalid.",
                    Instance = HttpContext?.Request.Path
                };
                if (HttpContext is not null)
                    validationProblem.Extensions["traceId"] = HttpContext.TraceIdentifier;
                return BadRequest(validationProblem);
            }
        }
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
