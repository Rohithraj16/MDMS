using System.Globalization;
using MDMS.API.Security;
using MDMS.Application.Access;
using MDMS.Application.Bills;
using MDMS.Application.Common;
using MDMS.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Authorize(Policy = AuthorizationPolicies.AnyAuthenticated)]
[Route("api/bills")]
public sealed class BillsController(
    IBillQueries billQueries,
    ICurrentUserService currentUser,
    TimeProvider timeProvider) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<BillListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<PagedResult<BillListItemDto>>> GetPaged(
        [FromQuery] Guid? customerId,
        [FromQuery] PagedQuery query,
        [FromQuery] BillStatus? status,
        CancellationToken cancellationToken)
    {
        if (currentUser.Role != Role.EndUser) return Forbid();
        if (!customerId.HasValue)
            return BadRequestProblem("customerId is required.");
        if (currentUser.UserId != customerId.Value)
            return StatusCode(StatusCodes.Status403Forbidden, CreateProblem(
                StatusCodes.Status403Forbidden, "Forbidden", "You can only view your own bills."));

        return Ok(await billQueries.GetPagedAsync(customerId.Value, query, status, cancellationToken));
    }

    [HttpGet("summary")]
    [ProducesResponseType(typeof(BillSummaryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<BillSummaryDto>> GetSummary(
        [FromQuery] Guid? customerId,
        CancellationToken cancellationToken)
    {
        if (currentUser.Role != Role.EndUser) return Forbid();
        if (!customerId.HasValue)
            return BadRequestProblem("customerId is required.");
        if (currentUser.UserId != customerId.Value)
            return StatusCode(StatusCodes.Status403Forbidden, CreateProblem(
                StatusCodes.Status403Forbidden, "Forbidden", "You can only view your own bills."));

        return Ok(await billQueries.GetSummaryAsync(customerId.Value, cancellationToken));
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(BillDetailsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<BillDetailsDto>> GetById(Guid id, CancellationToken cancellationToken)
    {
        if (currentUser.Role != Role.EndUser) return Forbid();
        if (!currentUser.UserId.HasValue)
            return NotFoundProblem(id);

        var bill = await billQueries.GetByIdAsync(id, currentUser.UserId.Value, cancellationToken);
        return bill is null ? NotFoundProblem(id) : Ok(bill);
    }

    [HttpGet("{id:guid}/pdf")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DownloadPdf(Guid id, CancellationToken cancellationToken)
    {
        if (!currentUser.UserId.HasValue)
            return NotFoundProblem(id);

        var bill = await billQueries.GetByIdAsync(id, currentUser.UserId.Value, cancellationToken);
        if (bill is null)
            return NotFoundProblem(id);

        var doc = new SimplePdfDocument(
            "Electricity Bill Statement",
            $"Bill ID: {bill.Id}",
            bill.BillingMonth.ToString("MMMM yyyy", CultureInfo.InvariantCulture),
            timeProvider.GetUtcNow());
        doc.AddKeyValue("Billing Month", bill.BillingMonth.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        doc.AddKeyValue("Due Date", bill.DueDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        doc.AddKeyValue("Status", bill.Status.ToString());
        doc.AddKeyValue("Total Units (kWh)", bill.UnitsKwh.ToString("0.###", CultureInfo.InvariantCulture));
        doc.AddKeyValue("Total Amount", $"INR {bill.Amount.ToString("0.00", CultureInfo.InvariantCulture)}");
        if (bill.PaidOn.HasValue)
        {
            doc.AddKeyValue("Paid On (UTC)", bill.PaidOn.Value.ToUniversalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }

        doc.AddSectionHeading("Daily Readings and Charges");
        doc.AddTable(
            ["Date", "Reading (kWh)", "Consumption (kWh)", "Cost (INR)"],
            [120, 130, 140, 110],
            bill.Days.Select(d => new[]
            {
                d.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                d.Reading.ToString("0.###", CultureInfo.InvariantCulture),
                d.Consumption.ToString("0.###", CultureInfo.InvariantCulture),
                d.Cost.ToString("0.00", CultureInfo.InvariantCulture)
            }));

        return File(doc.ToBytes(), "application/pdf", $"bill-{bill.BillingMonth:yyyy-MM}.pdf");
    }

    private BadRequestObjectResult BadRequestProblem(string detail) =>
        BadRequest(CreateProblem(StatusCodes.Status400BadRequest, "Invalid query parameter", detail));

    private NotFoundObjectResult NotFoundProblem(Guid id) =>
        NotFound(CreateProblem(StatusCodes.Status404NotFound, "Bill not found", $"No bill exists with id '{id}'."));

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
