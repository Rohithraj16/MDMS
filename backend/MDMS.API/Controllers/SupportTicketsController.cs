using System.ComponentModel.DataAnnotations;
using MDMS.API.Security;
using MDMS.Application.Access;
using MDMS.Application.Common;
using MDMS.Application.SupportTickets;
using MDMS.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Authorize(Policy = AuthorizationPolicies.AnyAuthenticated)]
[Route("api/support-tickets")]
public sealed class SupportTicketsController(
    ISupportTicketService supportTicketService,
    ICurrentUser? currentUser = null) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<SupportTicketDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<PagedResult<SupportTicketDto>>> GetPaged(
        [FromQuery] PagedQuery query,
        [FromQuery] SupportTicketStatus? status,
        [FromQuery] SupportTicketCategory? category,
        [FromQuery] Guid? zoneId,
        CancellationToken cancellationToken)
    {
        if (currentUser?.Role == Role.ZoneAdmin && zoneId.HasValue && currentUser.ZoneId != zoneId.Value)
        {
            return StatusCode(StatusCodes.Status403Forbidden,
                CreateProblem(StatusCodes.Status403Forbidden, "Forbidden", "You can only view support tickets for your assigned zone."));
        }

        return Ok(await supportTicketService.GetPagedAsync(query, status, category, zoneId, cancellationToken));
    }

    [HttpGet("summary")]
    [ProducesResponseType(typeof(SupportTicketSummaryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<SupportTicketSummaryDto>> GetSummary(
        [FromQuery] Guid? zoneId,
        CancellationToken cancellationToken)
    {
        if (currentUser?.Role == Role.ZoneAdmin && zoneId.HasValue && currentUser.ZoneId != zoneId.Value)
        {
            return StatusCode(StatusCodes.Status403Forbidden,
                CreateProblem(StatusCodes.Status403Forbidden, "Forbidden", "You can only view support ticket summaries for your assigned zone."));
        }

        return Ok(await supportTicketService.GetSummaryAsync(zoneId, cancellationToken));
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(SupportTicketDetailsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SupportTicketDetailsDto>> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await supportTicketService.GetByIdAsync(id, cancellationToken);
        return ToActionResult(result, created: false);
    }

    [HttpPost]
    [ProducesResponseType(typeof(SupportTicketDetailsDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<SupportTicketDetailsDto>> Create(
        [FromBody] CreateSupportTicketHttpRequest request,
        CancellationToken cancellationToken)
    {
        var result = await supportTicketService.CreateAsync(
            new CreateSupportTicketCommand(
                request.Category,
                request.Subject,
                request.Description,
                request.BillId,
                request.PaymentId),
            cancellationToken);

        return ToActionResult(result, created: true);
    }

    [HttpPost("{id:guid}/notes")]
    [ProducesResponseType(typeof(SupportTicketDetailsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SupportTicketDetailsDto>> AddFollowUp(
        Guid id,
        [FromBody] AddTicketFollowUpHttpRequest request,
        CancellationToken cancellationToken)
    {
        var result = await supportTicketService.AddFollowUpAsync(id, request.Note, cancellationToken);
        return ToActionResult(result, created: false);
    }

    [HttpPatch("{id:guid}/status")]
    [Authorize(Policy = AuthorizationPolicies.ZoneAdminOrAbove)]
    [ProducesResponseType(typeof(SupportTicketDetailsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SupportTicketDetailsDto>> UpdateStatus(
        Guid id,
        [FromBody] UpdateSupportTicketStatusHttpRequest request,
        CancellationToken cancellationToken)
    {
        var result = await supportTicketService.UpdateStatusAsync(
            id,
            new UpdateSupportTicketStatusCommand(request.Status, request.ResolutionNote, request.AssignedToUserId),
            cancellationToken);

        return ToActionResult(result, created: false);
    }

    private ActionResult<SupportTicketDetailsDto> ToActionResult(
        SupportTicketOperationResult<SupportTicketDetailsDto> result,
        bool created) =>
        result.Outcome switch
        {
            SupportTicketOperationOutcome.Success when result.Value is not null => created
                ? CreatedAtAction(nameof(GetById), new { id = result.Value.Ticket.Id }, result.Value)
                : Ok(result.Value),
            SupportTicketOperationOutcome.NotFound => NotFound(CreateProblem(StatusCodes.Status404NotFound, "Support ticket not found", result.Error ?? "Support ticket not found.")),
            SupportTicketOperationOutcome.Forbidden => StatusCode(StatusCodes.Status403Forbidden, CreateProblem(StatusCodes.Status403Forbidden, "Forbidden", result.Error ?? "Access denied.")),
            SupportTicketOperationOutcome.InvalidState => Conflict(CreateProblem(StatusCodes.Status409Conflict, "Invalid ticket state", result.Error ?? "Ticket cannot be modified in its current state.")),
            _ => BadRequest(new ValidationProblemDetails(
                result.FieldErrors?.ToDictionary(pair => pair.Key, pair => pair.Value) ?? new Dictionary<string, string[]>())
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Validation failed",
                Detail = result.Error ?? "Invalid support ticket request.",
                Instance = HttpContext.Request.Path
            })
        };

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

public sealed record CreateSupportTicketHttpRequest(
    SupportTicketCategory Category,
    [Required, MinLength(3), MaxLength(200)] string Subject,
    [Required, MinLength(5), MaxLength(4000)] string Description,
    Guid? BillId = null,
    Guid? PaymentId = null);

public sealed record AddTicketFollowUpHttpRequest(
    [Required, MinLength(3), MaxLength(1000)] string Note);

public sealed record UpdateSupportTicketStatusHttpRequest(
    SupportTicketStatus Status,
    [MaxLength(2000)] string? ResolutionNote = null,
    Guid? AssignedToUserId = null);
