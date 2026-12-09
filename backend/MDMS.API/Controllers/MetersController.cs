using MDMS.API.Security;
using MDMS.Application.Access;
using MDMS.Application.Common;
using MDMS.Application.Imports;
using MDMS.Application.Meters;
using MDMS.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Authorize(Policy = AuthorizationPolicies.AnyAuthenticated)]
[Route("api/meters")]
public sealed class MetersController(
    IMeterQueries meterQueries,
    IMeterService meterService,
    ICsvImportService csvImportService,
    IResourceAccessService resourceAccessService) : ControllerBase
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

    [HttpGet("summary")]
    [ProducesResponseType(typeof(MeterSummaryDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<MeterSummaryDto>> GetSummary(
        [FromQuery] Guid? zoneId,
        CancellationToken cancellationToken)
    {
        return Ok(await meterQueries.GetSummaryAsync(zoneId, cancellationToken));
    }

    [HttpPost]
    [Authorize(Policy = AuthorizationPolicies.ZoneAdminOrAbove)]
    [ProducesResponseType(typeof(MeterDetailsDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<MeterDetailsDto>> Create(
        [FromBody] CreateMeterRequest request,
        CancellationToken cancellationToken)
    {
        var result = await meterService.CreateAsync(request, cancellationToken);
        return ToMutationActionResult(result, created: true);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = AuthorizationPolicies.ZoneAdminOrAbove)]
    [ProducesResponseType(typeof(MeterDetailsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<MeterDetailsDto>> Update(
        Guid id,
        [FromBody] UpdateMeterRequest request,
        CancellationToken cancellationToken)
    {
        var result = await meterService.UpdateAsync(id, request, cancellationToken);
        return ToMutationActionResult(result, created: false);
    }

    [HttpPatch("{id:guid}/status")]
    [Authorize(Policy = AuthorizationPolicies.ZoneAdminOrAbove)]
    [ProducesResponseType(typeof(MeterDetailsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MeterDetailsDto>> UpdateStatus(
        Guid id,
        [FromBody] UpdateMeterStatusRequest request,
        CancellationToken cancellationToken)
    {
        var result = await meterService.UpdateStatusAsync(id, request.Status, request.Reason, cancellationToken);
        return ToMutationActionResult(result, created: false);
    }

    [HttpGet("{id:guid}/history")]
    [ProducesResponseType(typeof(IReadOnlyList<MeterStatusHistoryItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<MeterStatusHistoryItemDto>>> GetStatusHistory(
        Guid id,
        CancellationToken cancellationToken)
    {
        var access = await resourceAccessService.CheckMeterAsync(id, cancellationToken);
        if (access == ResourceAccessResult.NotFound) return NotFound(CreateNotFoundProblem(id));
        if (access == ResourceAccessResult.Forbidden) return Forbid();

        var history = await meterQueries.GetStatusHistoryAsync(id, cancellationToken);
        return history is null ? NotFound(CreateNotFoundProblem(id)) : Ok(history);
    }

    [HttpGet("export")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ExportCsv(
        [FromQuery] PagedQuery query,
        [FromQuery] Guid? zoneId,
        [FromQuery] MeterStatus? status,
        CancellationToken cancellationToken)
    {
        var bytes = await meterQueries.ExportCsvAsync(query, zoneId, status, cancellationToken);
        return File(bytes, "text/csv; charset=utf-8", $"meters-{DateTime.UtcNow:yyyyMMdd-HHmmss}.csv");
    }

    [HttpPost("import/preview")]
    [Authorize(Policy = AuthorizationPolicies.ZoneAdminOrAbove)]
    [RequestSizeLimit(2 * 1024 * 1024)]
    [ProducesResponseType(typeof(MeterImportPreviewDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<MeterImportPreviewDto>> PreviewImport(
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        if (file is null)
        {
            return BadRequest(CreateProblem(StatusCodes.Status400BadRequest, "Missing CSV file", "A CSV file must be uploaded."));
        }

        await using var stream = file.OpenReadStream();
        var preview = await csvImportService.PreviewMetersAsync(file.FileName, file.Length, stream, cancellationToken);
        return Ok(preview);
    }

    [HttpPost("import/confirm")]
    [Authorize(Policy = AuthorizationPolicies.ZoneAdminOrAbove)]
    [ProducesResponseType(typeof(CsvImportCommitResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(CsvImportCommitResultDto), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<CsvImportCommitResultDto>> ConfirmImport(
        [FromBody] MeterImportConfirmRequest request,
        CancellationToken cancellationToken)
    {
        var result = await csvImportService.ConfirmMetersAsync(request, cancellationToken);
        return result.Succeeded ? Ok(result) : BadRequest(result);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(MeterDetailsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MeterDetailsDto>> GetById(Guid id, CancellationToken cancellationToken)
    {
        var access = await resourceAccessService.CheckMeterAsync(id, cancellationToken);
        if (access == ResourceAccessResult.NotFound) return NotFound(CreateNotFoundProblem(id));
        if (access == ResourceAccessResult.Forbidden) return Forbid();

        var meter = await meterQueries.GetByIdAsync(id, cancellationToken);
        if (meter is null) return NotFound(CreateNotFoundProblem(id));
        return Ok(meter);
    }

    [HttpGet("{id:guid}/readings")]
    [ProducesResponseType(typeof(PagedResult<MeterReadingDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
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
        var access = await resourceAccessService.CheckMeterAsync(id, cancellationToken);
        if (access == ResourceAccessResult.NotFound) return NotFound(CreateNotFoundProblem(id));
        if (access == ResourceAccessResult.Forbidden) return Forbid();

        var readings = await meterQueries.GetReadingsAsync(id, from, to, range, page, pageSize, cancellationToken);
        if (readings is null) return NotFound(CreateNotFoundProblem(id));
        return Ok(readings);
    }

    private ActionResult<MeterDetailsDto> ToMutationActionResult(MeterMutationResult result, bool created)
    {
        switch (result.Outcome)
        {
            case MeterMutationOutcome.Success:
                return created
                    ? CreatedAtAction(nameof(GetById), new { id = result.Meter!.Id }, result.Meter)
                    : Ok(result.Meter);
            case MeterMutationOutcome.NotFound:
                return NotFound(CreateProblem(StatusCodes.Status404NotFound, "Meter not found", result.ErrorMessage ?? "Meter was not found."));
            case MeterMutationOutcome.Forbidden:
                return StatusCode(StatusCodes.Status403Forbidden, CreateProblem(StatusCodes.Status403Forbidden, "Forbidden", result.ErrorMessage ?? "Access denied."));
            case MeterMutationOutcome.Conflict:
                return Conflict(CreateProblem(StatusCodes.Status409Conflict, "Conflict", result.ErrorMessage ?? "Meter already exists."));
            default:
            {
                var fieldErrors = result.FieldErrors?.ToDictionary(pair => pair.Key, pair => pair.Value)
                    ?? new Dictionary<string, string[]>();
                var validationProblem = new ValidationProblemDetails(fieldErrors)
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "Validation failed",
                    Detail = result.ErrorMessage ?? "One or more meter fields are invalid.",
                    Instance = HttpContext?.Request.Path
                };
                if (HttpContext is not null)
                    validationProblem.Extensions["traceId"] = HttpContext.TraceIdentifier;
                return BadRequest(validationProblem);
            }
        }
    }

    private ProblemDetails CreateNotFoundProblem(Guid id) =>
        CreateProblem(StatusCodes.Status404NotFound, "Meter not found", $"No meter exists with id '{id}'.");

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
