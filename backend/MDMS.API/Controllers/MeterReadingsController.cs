using MDMS.API.Security;
using MDMS.Application.Access;
using MDMS.Application.Meters;
using MDMS.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Authorize(Policy = AuthorizationPolicies.AnyAuthenticated)]
[Route("api/meters")]
public sealed class MeterReadingsController(
    IMeterQueries meterQueries,
    IReadingIngestionService ingestionService,
    IResourceAccessService resourceAccess,
    ICurrentUserService currentUser,
    TimeProvider clock) : ControllerBase
{
    [HttpPost("{id:guid}/readings")]
    [Authorize(Policy = AuthorizationPolicies.EnterpriseAdminOnly)]
    [ProducesResponseType(typeof(ReadingIngestionResult), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReadingIngestionResult>> AddReading(
        Guid id,
        [FromBody] AddMeterReadingRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await ingestionService.AddAsync(
                id, request.Value, request.Timestamp ?? clock.GetUtcNow(), currentUser.UserId, cancellationToken);
            return StatusCode(StatusCodes.Status201Created, result);
        }
        catch (KeyNotFoundException)
        {
            return NotFound(new ProblemDetails { Status = StatusCodes.Status404NotFound, Title = "Meter not found" });
        }
    }

    [HttpGet("{id:guid}/readings/latest")]
    [ProducesResponseType(typeof(MeterReadingDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MeterReadingDto>> GetLatest(Guid id, CancellationToken cancellationToken)
    {
        var access = await resourceAccess.CheckMeterAsync(id, cancellationToken);
        if (access == ResourceAccessResult.Forbidden) return Forbid();
        if (access == ResourceAccessResult.NotFound) return NotFound();
        var reading = await meterQueries.GetLatestReadingAsync(id, cancellationToken);
        return reading is null ? NotFound() : Ok(reading);
    }

    [HttpGet("{id:guid}/consumption")]
    [ProducesResponseType(typeof(IReadOnlyList<MeterConsumptionPointDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<MeterConsumptionPointDto>>> GetConsumption(
        Guid id, [FromQuery] DateTimeOffset? from, [FromQuery] DateTimeOffset? to,
        [FromQuery] string? grouping, CancellationToken cancellationToken)
    {
        if (!from.HasValue || !to.HasValue)
            return BadRequest(new ProblemDetails { Status = 400, Title = "from and to are required." });
        var hourly = grouping?.Equals("hour", StringComparison.OrdinalIgnoreCase) == true;
        if (!hourly && !grouping?.Equals("day", StringComparison.OrdinalIgnoreCase) == true)
            return BadRequest(new ProblemDetails { Status = 400, Title = "grouping must be hour or day." });
        var access = await resourceAccess.CheckMeterAsync(id, cancellationToken);
        if (access == ResourceAccessResult.Forbidden) return Forbid();
        if (access == ResourceAccessResult.NotFound) return NotFound();
        var points = await meterQueries.GetConsumptionAsync(id, from.Value, to.Value, hourly, cancellationToken);
        return points is null ? NotFound() : Ok(points);
    }
}

public sealed record AddMeterReadingRequest(decimal Value, DateTimeOffset? Timestamp = null);
