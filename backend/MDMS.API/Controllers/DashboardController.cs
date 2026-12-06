using MDMS.Application.Access;
using MDMS.Application.Dashboards;
using MDMS.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Authorize(Roles = "EndUser,ZoneAdmin,Enterprise")]
[Route("api/dashboard")]
public sealed class DashboardController(
    IDashboardQueries dashboardQueries,
    ICurrentUser currentUser) : ControllerBase
{
    [HttpGet("end-user")]
    [ProducesResponseType(typeof(EndUserDashboardDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EndUserDashboardDto>> GetEndUser(
        [FromQuery] Guid? userId,
        CancellationToken cancellationToken)
    {
        if (!userId.HasValue)
            return BadRequestProblem("userId is required.");
        if (currentUser.Role is not (Role.EndUser or Role.Enterprise))
            return ForbiddenProblem("You are not allowed to view end-user dashboards.");
        if (currentUser.Role == Role.EndUser && currentUser.UserId != userId.Value)
            return StatusCode(
                StatusCodes.Status403Forbidden,
                CreateProblem(StatusCodes.Status403Forbidden, "Forbidden", "You can only view your own dashboard."));

        var dashboard = await dashboardQueries.GetEndUserAsync(userId.Value, cancellationToken);
        return dashboard is null
            ? NotFound(CreateProblem(
                StatusCodes.Status404NotFound,
                "Customer not found",
                $"No end user exists with id '{userId.Value}'."))
            : Ok(dashboard);
    }

    [HttpGet("enterprise")]
    [Authorize(Roles = "Enterprise")]
    [ProducesResponseType(typeof(EnterpriseDashboardDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<EnterpriseDashboardDto>> GetEnterprise(
        [FromQuery] string? range,
        CancellationToken cancellationToken)
    {
        var parsedRange = string.IsNullOrWhiteSpace(range)
            ? ConsumptionRange.Month
            : range.Trim().ToLowerInvariant() switch
            {
                "day" => ConsumptionRange.Day,
                "week" => ConsumptionRange.Week,
                "month" => ConsumptionRange.Month,
                "year" => ConsumptionRange.Year,
                _ => (ConsumptionRange?)null
            };
        if (!parsedRange.HasValue)
            return BadRequestProblem("range must be one of: day, week, month, year.");

        return Ok(await dashboardQueries.GetEnterpriseAsync(parsedRange.Value, cancellationToken));
    }

    [HttpGet("enterprise-map")]
    [Authorize(Roles = "Enterprise")]
    [ProducesResponseType(typeof(IReadOnlyList<EnterpriseMapZoneDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<EnterpriseMapZoneDto>>> GetEnterpriseMap(
        CancellationToken cancellationToken)
    {
        return Ok(await dashboardQueries.GetEnterpriseMapAsync(cancellationToken));
    }

    [HttpGet("consumption")]
    [ProducesResponseType(typeof(IReadOnlyList<ConsumptionPointDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<ConsumptionPointDto>>> GetConsumption(
        [FromQuery] string? scope,
        [FromQuery] Guid? id,
        [FromQuery] string? range,
        CancellationToken cancellationToken)
    {
        var parsedScope = scope?.Trim().ToLowerInvariant() switch
        {
            "user" => ConsumptionScope.User,
            "zone" => ConsumptionScope.Zone,
            "enterprise" => ConsumptionScope.Enterprise,
            _ => (ConsumptionScope?)null
        };
        if (!parsedScope.HasValue)
            return BadRequestProblem("scope must be one of: user, zone, enterprise.");

        var parsedRange = range?.Trim().ToLowerInvariant() switch
        {
            "day" => ConsumptionRange.Day,
            "week" => ConsumptionRange.Week,
            "month" => ConsumptionRange.Month,
            "year" => ConsumptionRange.Year,
            _ => (ConsumptionRange?)null
        };
        if (!parsedRange.HasValue)
            return BadRequestProblem("range must be one of: day, week, month, year.");

        if ((parsedScope is ConsumptionScope.User or ConsumptionScope.Zone) && !id.HasValue)
            return BadRequestProblem("id is required for user and zone scopes.");

        if (parsedScope == ConsumptionScope.User)
        {
            if (currentUser.Role == Role.EndUser && currentUser.UserId != id)
                return ForbiddenProblem("You can only view your own consumption.");
            if (currentUser.Role is not (Role.EndUser or Role.Enterprise))
                return ForbiddenProblem("You are not allowed to view user consumption.");
        }
        else if (parsedScope == ConsumptionScope.Zone)
        {
            if (currentUser.Role == Role.ZoneAdmin && currentUser.ZoneId != id)
                return ForbiddenProblem("You can only view consumption for your own zone.");
            if (currentUser.Role is not (Role.ZoneAdmin or Role.Enterprise))
                return ForbiddenProblem("You are not allowed to view zone consumption.");
        }
        else if (currentUser.Role != Role.Enterprise)
        {
            return ForbiddenProblem("Only enterprise users can view enterprise consumption.");
        }

        var points = await dashboardQueries.GetConsumptionAsync(
            parsedScope.Value,
            id,
            parsedRange.Value,
            cancellationToken);
        return points is null
            ? NotFound(CreateProblem(
                StatusCodes.Status404NotFound,
                "Dashboard scope not found",
                "The requested user or zone does not exist."))
            : Ok(points);
    }

    private BadRequestObjectResult BadRequestProblem(string detail) =>
        BadRequest(CreateProblem(StatusCodes.Status400BadRequest, "Invalid query parameter", detail));

    private ObjectResult ForbiddenProblem(string detail) =>
        StatusCode(
            StatusCodes.Status403Forbidden,
            CreateProblem(StatusCodes.Status403Forbidden, "Forbidden", detail));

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
