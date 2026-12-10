using System.Globalization;
using MDMS.API.Security;
using MDMS.Application.Access;
using MDMS.Application.Bills;
using MDMS.Application.Common;
using MDMS.Application.Settings;
using MDMS.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Authorize(Policy = AuthorizationPolicies.AnyAuthenticated)]
[Route("api/bills")]
public sealed class BillsController(
    IBillQueries billQueries,
    IBillGenerationService billGenerationService,
    ICurrentUserService currentUser,
    TimeProvider timeProvider,
    ISettingsQueries? settingsQueries = null) : ControllerBase
{
    [HttpPost("generate")]
    [Authorize(Policy = AuthorizationPolicies.EnterpriseAdminOnly)]
    [ProducesResponseType(typeof(BillGenerationResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<BillGenerationResult>> Generate(
        [FromBody] GenerateBillsRequest request,
        CancellationToken cancellationToken)
    {
        if (request.BillingMonth.Day != 1)
            return BadRequestProblem("BillingMonth must be the first day of the selected month.");

        return Ok(await billGenerationService.GenerateAsync(
            request.BillingMonth, currentUser.UserId, cancellationToken));
    }

    [HttpGet("overview")]
    [Authorize(Policy = AuthorizationPolicies.ZoneAdminOrAbove)]
    [ProducesResponseType(typeof(BillOverviewDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<BillOverviewDto>> GetOverview(
        [FromQuery] Guid? zoneId = null,
        [FromQuery] DateOnly? billingMonth = null,
        CancellationToken cancellationToken = default)
    {
        return Ok(await billQueries.GetOverviewAsync(zoneId, billingMonth, cancellationToken));
    }

    [HttpGet("generation-history")]
    [Authorize(Policy = AuthorizationPolicies.EnterpriseAdminOnly)]
    [ProducesResponseType(typeof(IReadOnlyList<BillGenerationRunDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<BillGenerationRunDto>>> GetGenerationHistory(
        [FromQuery] int count = 20,
        CancellationToken cancellationToken = default)
    {
        return Ok(await billQueries.GetGenerationHistoryAsync(count, cancellationToken));
    }

    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<BillListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(PagedResult<EnterpriseBillListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetPaged(
        [FromQuery] Guid? customerId,
        [FromQuery] PagedQuery query,
        [FromQuery] BillStatus? status,
        [FromQuery] Guid? zoneId = null,
        [FromQuery] DateOnly? billingMonth = null,
        CancellationToken cancellationToken = default)
    {
        if (currentUser.Role == Role.EndUser)
        {
            var effectiveCustomerId = customerId ?? currentUser.UserId;
            if (!effectiveCustomerId.HasValue)
                return BadRequestProblem("customerId is required.");
            if (currentUser.UserId != effectiveCustomerId.Value)
                return StatusCode(StatusCodes.Status403Forbidden, CreateProblem(
                    StatusCodes.Status403Forbidden, "Forbidden", "You can only view your own bills."));

            return Ok(await billQueries.GetPagedAsync(effectiveCustomerId.Value, query, status, cancellationToken));
        }

        if (currentUser.Role is Role.ZoneAdmin or Role.Enterprise)
        {
            if (currentUser.Role == Role.ZoneAdmin && zoneId.HasValue && currentUser.ZoneId != zoneId.Value)
                return StatusCode(StatusCodes.Status403Forbidden, CreateProblem(
                    StatusCodes.Status403Forbidden, "Forbidden", "You can only view bills for your assigned zone."));

            return Ok(await billQueries.GetAdminPagedAsync(query, zoneId, billingMonth, status, customerId, cancellationToken));
        }

        return Forbid();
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
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<BillDetailsDto>> GetById(Guid id, CancellationToken cancellationToken)
    {
        if (!currentUser.UserId.HasValue)
            return NotFoundProblem(id);

        var bill = currentUser.Role == Role.EndUser
            ? await billQueries.GetByIdAsync(id, currentUser.UserId.Value, cancellationToken)
            : await billQueries.GetAccessibleByIdAsync(id, cancellationToken);
        return bill is null ? NotFoundProblem(id) : Ok(bill);
    }

    [HttpGet("{id:guid}/pdf")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DownloadPdf(Guid id, CancellationToken cancellationToken)
    {
        if (!currentUser.UserId.HasValue)
            return NotFoundProblem(id);

        var bill = currentUser.Role == Role.EndUser
            ? await billQueries.GetByIdAsync(id, currentUser.UserId.Value, cancellationToken)
            : await billQueries.GetAccessibleByIdAsync(id, cancellationToken);
        if (bill is null)
            return NotFoundProblem(id);

        var enterpriseSettings = settingsQueries is null
            ? null
            : await settingsQueries.GetEnterpriseSettingsAsync(cancellationToken);
        var currency = string.IsNullOrWhiteSpace(enterpriseSettings?.Currency) ? "INR" : enterpriseSettings.Currency!;

        var doc = new SimplePdfDocument(
            "Electricity Bill Statement",
            $"Bill ID: {bill.Id}",
            bill.BillingMonth.ToString("MMMM yyyy", CultureInfo.InvariantCulture),
            timeProvider.GetUtcNow());
        if (!string.IsNullOrWhiteSpace(bill.MeterNumber))
            doc.AddKeyValue("Meter Number", bill.MeterNumber);
        doc.AddKeyValue("Billing Month", bill.BillingMonth.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        doc.AddKeyValue("Due Date", bill.DueDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        doc.AddKeyValue("Status", bill.Status.ToString());
        doc.AddKeyValue("Total Units (kWh)", bill.UnitsKwh.ToString("0.###", CultureInfo.InvariantCulture));
        doc.AddSectionHeading("Charge Breakdown");
        doc.AddKeyValue("Energy Charge", $"{currency} {bill.EnergyCharge.ToString("0.00", CultureInfo.InvariantCulture)}");
        doc.AddKeyValue("Fixed Charge", $"{currency} {bill.FixedCharge.ToString("0.00", CultureInfo.InvariantCulture)}");
        doc.AddKeyValue("Tax", $"{currency} {bill.Tax.ToString("0.00", CultureInfo.InvariantCulture)}");
        if (bill.LateFee > 0m)
            doc.AddKeyValue("Late Fee", $"{currency} {bill.LateFee.ToString("0.00", CultureInfo.InvariantCulture)}");
        doc.AddKeyValue("Total Amount", $"{currency} {bill.Amount.ToString("0.00", CultureInfo.InvariantCulture)}");
        if (bill.PaidOn.HasValue)
        {
            doc.AddKeyValue("Paid On (UTC)", bill.PaidOn.Value.ToUniversalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }

        doc.AddSectionHeading("Daily Readings and Charges");
        doc.AddTable(
            ["Date", "Reading (kWh)", "Consumption (kWh)", $"Cost ({currency})"],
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
