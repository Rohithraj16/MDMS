using System.ComponentModel.DataAnnotations;
using MDMS.API.Security;
using MDMS.Application.Access;
using MDMS.Application.Common;
using MDMS.Application.Customers;
using MDMS.Application.Imports;
using MDMS.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Authorize(Policy = AuthorizationPolicies.AnyAuthenticated)]
[Route("api/customers")]
public sealed class CustomersController(
    ICustomerQueries customerQueries,
    ICsvImportService csvImportService,
    IResourceAccessService resourceAccessService,
    ICustomerService? customerService = null) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<CustomerListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<CustomerListItemDto>>> GetPaged(
        [FromQuery] PagedQuery query,
        [FromQuery] Guid? zoneId,
        [FromQuery] UserStatus? status,
        CancellationToken cancellationToken)
    {
        var result = await customerQueries.GetPagedAsync(query, zoneId, status, cancellationToken);
        return Ok(result);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(CustomerDetailsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CustomerDetailsDto>> GetById(Guid id, CancellationToken cancellationToken)
    {
        var access = await resourceAccessService.CheckCustomerAsync(id, cancellationToken);
        if (access == ResourceAccessResult.NotFound) return NotFound(CreateNotFoundProblem(id));
        if (access == ResourceAccessResult.Forbidden) return Forbid();

        var customer = await customerQueries.GetByIdAsync(id, cancellationToken);
        if (customer is null) return NotFound(CreateNotFoundProblem(id));
        return Ok(customer);
    }

    [HttpPost]
    [Authorize(Policy = AuthorizationPolicies.ZoneAdminOrAbove)]
    [ProducesResponseType(typeof(CustomerDetailsDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CustomerDetailsDto>> Create(
        [FromBody] CreateCustomerHttpRequest request,
        CancellationToken cancellationToken)
    {
        if (customerService is null)
            return StatusCode(StatusCodes.Status501NotImplemented, CreateProblem(StatusCodes.Status501NotImplemented, "Not configured", "Customer creation service is unavailable."));

        var result = await customerService.CreateAsync(
            new CreateCustomerCommand(
                request.Name,
                request.Email,
                request.Phone,
                request.ZoneId,
                request.MeterNumber,
                request.TariffCategory),
            cancellationToken);

        return result.Outcome switch
        {
            CustomerCreateOutcome.Success when result.Customer is not null => CreatedAtAction(
                nameof(GetById),
                new { id = result.Customer.Id },
                result.Customer),
            CustomerCreateOutcome.Forbidden => StatusCode(StatusCodes.Status403Forbidden, CreateProblem(
                StatusCodes.Status403Forbidden, "Forbidden", result.ErrorMessage ?? "You cannot create a customer in that zone.")),
            CustomerCreateOutcome.EmailAlreadyInUse or CustomerCreateOutcome.MeterNumberConflict => Conflict(CreateProblem(
                StatusCodes.Status409Conflict, "Conflict", result.ErrorMessage ?? "Customer details conflict with an existing record.")),
            _ => BadRequest(new ValidationProblemDetails(
                result.FieldErrors?.ToDictionary(pair => pair.Key, pair => pair.Value) ?? new Dictionary<string, string[]>())
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Validation failed",
                Detail = result.ErrorMessage ?? "Invalid customer details.",
                Instance = HttpContext.Request.Path
            })
        };
    }

    [HttpPost("import/preview")]
    [Authorize(Roles = "ZoneAdmin")]
    [RequestSizeLimit(2 * 1024 * 1024)]
    [ProducesResponseType(typeof(CustomerImportPreviewDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<CustomerImportPreviewDto>> PreviewImport(
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        if (file is null)
        {
            return BadRequest(CreateProblem(StatusCodes.Status400BadRequest, "Missing CSV file", "A CSV file must be uploaded."));
        }

        await using var stream = file.OpenReadStream();
        var preview = await csvImportService.PreviewCustomersAsync(file.FileName, file.Length, stream, cancellationToken);
        return Ok(preview);
    }

    [HttpPost("import/confirm")]
    [Authorize(Roles = "ZoneAdmin")]
    [ProducesResponseType(typeof(CsvImportCommitResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(CsvImportCommitResultDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<CsvImportCommitResultDto>> ConfirmImport(
        [FromBody] CustomerImportConfirmRequest request,
        CancellationToken cancellationToken)
    {
        var result = await csvImportService.ConfirmCustomersAsync(request, cancellationToken);
        return result.Succeeded ? Ok(result) : BadRequest(result);
    }

    private ProblemDetails CreateNotFoundProblem(Guid id) =>
        CreateProblem(StatusCodes.Status404NotFound, "Customer not found", $"No customer exists with id '{id}'.");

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

public sealed record CreateCustomerHttpRequest(
    [Required, MinLength(1), MaxLength(200)] string Name,
    [Required, EmailAddress, MaxLength(320)] string Email,
    [Required, MinLength(6), MaxLength(32)] string Phone,
    Guid? ZoneId = null,
    [MaxLength(100)] string? MeterNumber = null,
    TariffCategory? TariffCategory = null);
