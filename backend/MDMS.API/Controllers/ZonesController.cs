using System.ComponentModel.DataAnnotations;
using MDMS.API.Security;
using MDMS.Application.Common;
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
    IZoneManagementService zoneManagementService,
    IDashboardQueries dashboardQueries,
    IResourceAccessService resourceAccessService) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = AuthorizationPolicies.EnterpriseAdminOnly)]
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

    [HttpGet("{id:guid}")]
    [Authorize(Policy = AuthorizationPolicies.EnterpriseAdminOnly)]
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

    [HttpPost]
    [Authorize(Policy = AuthorizationPolicies.EnterpriseAdminOnly)]
    [ProducesResponseType(typeof(ZoneDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(
        [FromBody] CreateZoneRequest request,
        CancellationToken cancellationToken)
    {
        var result = await zoneManagementService.CreateAsync(
            new CreateZoneCommand(
                request.Name,
                request.Location,
                request.Pincode,
                request.Latitude!.Value,
                request.Longitude!.Value,
                request.Description,
                request.Admin is null
                    ? null
                    : new ZoneAdminAssignment(
                        request.Admin.FullName,
                        request.Admin.Email,
                        request.Admin.PhoneNumber,
                        request.Admin.Password)),
            cancellationToken);

        if (result.Outcome == ZoneManagementOutcome.Success && result.Value is not null)
        {
            return CreatedAtAction(
                nameof(GetById),
                new { id = result.Value.Id },
                result.Value);
        }

        return ToProblem(result.Outcome, result.Errors);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = AuthorizationPolicies.EnterpriseAdminOnly)]
    [ProducesResponseType(typeof(ZoneDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(
        Guid id,
        [FromBody] UpdateZoneRequest request,
        CancellationToken cancellationToken)
    {
        var result = await zoneManagementService.UpdateAsync(
            new UpdateZoneCommand(
                id,
                request.Name,
                request.Location,
                request.Pincode,
                request.Latitude!.Value,
                request.Longitude!.Value,
                request.Description,
                request.Version!.Value),
            cancellationToken);
        return result.Outcome == ZoneManagementOutcome.Success && result.Value is not null
            ? Ok(result.Value)
            : ToProblem(result.Outcome, result.Errors);
    }

    [HttpPatch("{id:guid}/status")]
    [Authorize(Policy = AuthorizationPolicies.EnterpriseAdminOnly)]
    [ProducesResponseType(typeof(ZoneStatusChangeDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ChangeStatus(
        Guid id,
        [FromBody] ChangeZoneStatusRequest request,
        CancellationToken cancellationToken)
    {
        var result = await zoneManagementService.ChangeStatusAsync(
            new ChangeZoneStatusCommand(
                id,
                request.Status,
                request.Version!.Value,
                request.ConfirmDeactivation,
                request.ExpectedAffectedMeters),
            cancellationToken);
        return (result.Outcome is ZoneManagementOutcome.Success or ZoneManagementOutcome.ConfirmationRequired)
               && result.Value is not null
            ? Ok(result.Value)
            : ToProblem(result.Outcome, result.Errors);
    }

    [HttpPut("{id:guid}/admin")]
    [Authorize(Policy = AuthorizationPolicies.EnterpriseAdminOnly)]
    [ProducesResponseType(typeof(ZoneDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> AssignAdmin(
        Guid id,
        [FromBody] AssignZoneAdminHttpRequest request,
        CancellationToken cancellationToken)
    {
        var result = await zoneManagementService.AssignAdminAsync(
            new AssignZoneAdminCommand(
                id,
                request.Version!.Value,
                request.ExistingAdminUserId,
                request.NewAdmin is null
                    ? null
                    : new ZoneAdminAssignment(
                        request.NewAdmin.FullName,
                        request.NewAdmin.Email,
                        request.NewAdmin.PhoneNumber,
                        request.NewAdmin.Password)),
            cancellationToken);

        return result.Outcome == ZoneManagementOutcome.Success && result.Value is not null
            ? Ok(result.Value)
            : ToProblem(result.Outcome, result.Errors);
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
                new ZoneDashboardConsumptionPointDto(point.Label, point.ValueKwh)).ToArray(),
            dashboard.TotalCustomers,
            dashboard.TotalBills,
            dashboard.TotalConsumptionKwh,
            dashboard.OutstandingAmount,
            dashboard.CriticalAlertCount,
            dashboard.AdminName ?? zone.AdminName,
            dashboard.TotalMeters,
            dashboard.InactiveMeters,
            dashboard.FaultyOrRetiredMeters,
            dashboard.AverageUsagePercent,
            dashboard.CollectedAmount,
            dashboard.CollectionRatePercent,
            dashboard.OverdueCustomerCount,
            dashboard.LastSyncedAt,
            dashboard.OverdueCustomers,
            dashboard.RecentAlerts,
            dashboard.RecentActivity));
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

    private IActionResult ToProblem(ZoneManagementOutcome outcome, IReadOnlyList<string>? errors)
    {
        var (statusCode, title, detail) = outcome switch
        {
            ZoneManagementOutcome.NotFound =>
                (StatusCodes.Status404NotFound, "Zone not found", "The requested zone does not exist."),
            ZoneManagementOutcome.Conflict =>
                (StatusCodes.Status409Conflict, "Zone changed", "Refresh the zone and retry with its latest version."),
            ZoneManagementOutcome.InvalidAdmin =>
                (StatusCodes.Status409Conflict, "Zone Admin conflict", "The supplied Zone Admin email is already in use."),
            ZoneManagementOutcome.Failed =>
                (StatusCodes.Status500InternalServerError, "Zone operation failed", "The zone operation could not be completed."),
            _ =>
                (StatusCodes.Status400BadRequest, "Invalid zone request", "The zone request could not be completed.")
        };
        var problem = CreateProblem(statusCode, title, detail);
        if (errors is { Count: > 0 })
            problem.Extensions["errors"] = errors;
        return StatusCode(statusCode, problem);
    }
}

public sealed record CreateZoneRequest(
    [Required, StringLength(200, MinimumLength = 1), RegularExpression(@".*\S.*")]
    string Name,
    [Required, StringLength(300, MinimumLength = 1), RegularExpression(@".*\S.*")]
    string Location,
    [Required, StringLength(16, MinimumLength = 1), RegularExpression(@".*\S.*")]
    string Pincode,
    [Required, Range(typeof(decimal), "-90", "90")]
    decimal? Latitude,
    [Required, Range(typeof(decimal), "-180", "180")]
    decimal? Longitude,
    [StringLength(2000)]
    string? Description,
    ZoneAdminAssignmentRequest? Admin);

public sealed record UpdateZoneRequest(
    [Required, StringLength(200, MinimumLength = 1), RegularExpression(@".*\S.*")]
    string Name,
    [Required, StringLength(300, MinimumLength = 1), RegularExpression(@".*\S.*")]
    string Location,
    [Required, StringLength(16, MinimumLength = 1), RegularExpression(@".*\S.*")]
    string Pincode,
    [Required, Range(typeof(decimal), "-90", "90")]
    decimal? Latitude,
    [Required, Range(typeof(decimal), "-180", "180")]
    decimal? Longitude,
    [StringLength(2000)]
    string? Description,
    [Required]
    uint? Version);

public sealed record ChangeZoneStatusRequest(
    [EnumDataType(typeof(ZoneStatus))]
    ZoneStatus Status,
    [Required]
    uint? Version,
    bool ConfirmDeactivation,
    [Range(0, int.MaxValue)]
    int? ExpectedAffectedMeters);

public sealed record ZoneAdminAssignmentRequest(
    [Required, StringLength(200, MinimumLength = 1), RegularExpression(@".*\S.*")]
    string FullName,
    [Required, EmailAddress, StringLength(256)]
    string Email,
    [StringLength(32)]
    string? PhoneNumber,
    [StringLength(128)]
    string? Password = null);

public sealed record AssignZoneAdminHttpRequest(
    [Required] uint? Version,
    Guid? ExistingAdminUserId = null,
    ZoneAdminAssignmentRequest? NewAdmin = null);
