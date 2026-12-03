using MDMS.Application.Common;
using MDMS.Application.Zones;
using MDMS.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Authorize(Roles = "ZoneAdmin,Enterprise")]
[Route("api/[controller]")]
public sealed class ZonesController(IZoneQueries zoneQueries) : ControllerBase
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
}
