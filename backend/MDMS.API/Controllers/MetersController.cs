using MDMS.Application.Common;
using MDMS.Application.Meters;
using MDMS.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Authorize(Roles = "EndUser,ZoneAdmin,EnterpriseAdmin")]
[Route("api/meters")]
public sealed class MetersController(IMeterQueries meterQueries) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<MeterListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<MeterListItemDto>>> GetPaged(
        [FromQuery] PagedQuery query,
        [FromQuery] Guid? zoneId,
        [FromQuery] MeterStatus? status,
        CancellationToken cancellationToken)
    {
        var result = await meterQueries.GetPagedAsync(query, zoneId, status, cancellationToken);
        return Ok(result);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(MeterDetailsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MeterDetailsDto>> GetById(Guid id, CancellationToken cancellationToken)
    {
        var meter = await meterQueries.GetByIdAsync(id, cancellationToken);
        if (meter is null) return NotFound(CreateNotFoundProblem(id));
        return Ok(meter);
    }

    [HttpGet("{id:guid}/readings")]
    [ProducesResponseType(typeof(PagedResult<MeterReadingDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResult<MeterReadingDto>>> GetReadings(
        Guid id,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] string? range,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var readings = await meterQueries.GetReadingsAsync(id, from, to, range, page, pageSize, cancellationToken);
        if (readings is null) return NotFound(CreateNotFoundProblem(id));
        return Ok(readings);
    }

    private ProblemDetails CreateNotFoundProblem(Guid id)
    {
        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status404NotFound,
            Title = "Meter not found",
            Detail = $"No meter exists with id '{id}'.",
            Instance = HttpContext.Request.Path
        };
        problem.Extensions["traceId"] = HttpContext.TraceIdentifier;
        return problem;
    }
}
