using System.ComponentModel.DataAnnotations;
using MDMS.API.Security;
using MDMS.Application.Access;
using MDMS.Application.Accounts;
using MDMS.Application.Common;
using MDMS.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Authorize(Policy = AuthorizationPolicies.ZoneAdminOrAbove)]
[Route("api/approvals")]
public sealed class ApprovalsController(
    IProfileChangeService profileChangeService,
    ICurrentUser? currentUser = null) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<ProfileChangeRequestDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<PagedResult<ProfileChangeRequestDto>>> GetPaged(
        [FromQuery] ProfileChangeStatus? status,
        [FromQuery] Guid? zoneId,
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] bool historyOnly = false,
        CancellationToken cancellationToken = default)
    {
        if (currentUser?.Role == Role.ZoneAdmin && zoneId.HasValue && currentUser.ZoneId != zoneId.Value)
        {
            return StatusCode(StatusCodes.Status403Forbidden,
                CreateProblem(StatusCodes.Status403Forbidden, "Forbidden", "You can only view approval requests for your assigned zone."));
        }

        return Ok(await profileChangeService.GetApprovalsAsync(status, zoneId, search, page, pageSize, cancellationToken, historyOnly));
    }

    [HttpGet("summary")]
    [ProducesResponseType(typeof(ApprovalSummaryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ApprovalSummaryDto>> GetSummary(
        [FromQuery] Guid? zoneId,
        CancellationToken cancellationToken)
    {
        if (currentUser?.Role == Role.ZoneAdmin && zoneId.HasValue && currentUser.ZoneId != zoneId.Value)
        {
            return StatusCode(StatusCodes.Status403Forbidden,
                CreateProblem(StatusCodes.Status403Forbidden, "Forbidden", "You can only view approval summaries for your assigned zone."));
        }

        return Ok(await profileChangeService.GetSummaryAsync(zoneId, cancellationToken));
    }

    [HttpPost("{id:guid}/approve")]
    [ProducesResponseType(typeof(ProfileChangeRequestDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProfileChangeRequestDto>> Approve(
        Guid id,
        [FromBody] ApproveProfileChangeHttpRequest? request,
        CancellationToken cancellationToken)
    {
        var result = await profileChangeService.ApproveAsync(id, request?.Note, cancellationToken);
        return ToActionResult(result);
    }

    [HttpPost("{id:guid}/reject")]
    [ProducesResponseType(typeof(ProfileChangeRequestDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProfileChangeRequestDto>> Reject(
        Guid id,
        [FromBody] RejectProfileChangeHttpRequest request,
        CancellationToken cancellationToken)
    {
        var result = await profileChangeService.RejectAsync(id, request.Reason, cancellationToken);
        return ToActionResult(result);
    }

    private ActionResult<ProfileChangeRequestDto> ToActionResult(ApprovalReviewResult result) =>
        result.Outcome switch
        {
            ApprovalReviewOutcome.Success when result.Request is not null => Ok(result.Request),
            ApprovalReviewOutcome.NotFound => NotFound(CreateProblem(StatusCodes.Status404NotFound, "Request not found", result.Error ?? "Approval request was not found.")),
            ApprovalReviewOutcome.Forbidden => StatusCode(StatusCodes.Status403Forbidden, CreateProblem(StatusCodes.Status403Forbidden, "Forbidden", result.Error ?? "Access denied.")),
            ApprovalReviewOutcome.EmailAlreadyInUse or ApprovalReviewOutcome.InvalidState => Conflict(CreateProblem(StatusCodes.Status409Conflict, "Approval conflict", result.Error ?? "Request cannot be processed.")),
            _ => BadRequest(CreateProblem(StatusCodes.Status400BadRequest, "Validation failed", result.Error ?? "Invalid approval request."))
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

public sealed record ApproveProfileChangeHttpRequest([MaxLength(500)] string? Note = null);

public sealed record RejectProfileChangeHttpRequest(
    [Required, MinLength(3), MaxLength(500)] string Reason);
