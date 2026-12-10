using System.Globalization;
using MDMS.API.Security;
using MDMS.Application.Access;
using MDMS.Application.Common;
using MDMS.Application.Payments;
using MDMS.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[ApiController]
[Authorize(Policy = AuthorizationPolicies.AnyAuthenticated)]
[Route("api/payments")]
public sealed class PaymentsController(
    IPaymentService paymentService,
    ICurrentUserService currentUser,
    IHostEnvironment? environment = null) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType(typeof(PaymentOutcomeDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PaymentOutcomeDto>> Pay(
        [FromBody] CreatePaymentRequest request,
        CancellationToken cancellationToken)
    {
        if (currentUser.Role != Role.EndUser || !currentUser.UserId.HasValue)
            return Forbid();

        var simulationMode = PaymentSimulationMode.Default;
        var allowSimulation = environment is null || environment.IsDevelopment() || environment.IsEnvironment("Testing");
        if (allowSimulation && request.SimulationMode is PaymentSimulationMode mode && Enum.IsDefined(mode))
            simulationMode = mode;

        var result = await paymentService.PayAsync(
            request.BillId, currentUser.UserId.Value, request.Method, simulationMode, cancellationToken);
        if (!result.Succeeded && string.IsNullOrEmpty(result.TransactionId))
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Bill already paid",
                Detail = result.Message,
                Instance = HttpContext.Request.Path
            });
        return Ok(result);
    }

    [HttpGet("history")]
    [ProducesResponseType(typeof(PagedResult<PaymentHistoryItemDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<PaymentHistoryItemDto>>> GetHistory(
        [FromQuery] PagedQuery query,
        [FromQuery] PaymentStatus? status = null,
        [FromQuery] PaymentMethod? method = null,
        CancellationToken cancellationToken = default)
    {
        if (currentUser.Role != Role.EndUser || !currentUser.UserId.HasValue)
            return Forbid();
        return Ok(await paymentService.GetHistoryAsync(currentUser.UserId.Value, query, status, method, cancellationToken));
    }

    [HttpGet("{paymentId:guid}/receipt")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DownloadReceipt(Guid paymentId, CancellationToken cancellationToken)
    {
        if (currentUser.Role != Role.EndUser || !currentUser.UserId.HasValue)
            return Forbid();
        var receipt = await paymentService.GetReceiptAsync(paymentId, currentUser.UserId.Value, cancellationToken);
        if (receipt is null)
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Receipt not found",
                Detail = "No successful payment receipt exists for this account.",
                Instance = HttpContext.Request.Path
            });

        var currency = string.IsNullOrWhiteSpace(receipt.Currency) ? "INR" : receipt.Currency;
        var doc = new SimplePdfDocument(
            "Payment Receipt",
            $"Receipt ID: {receipt.PaymentId}",
            $"Bill for {receipt.BillingMonth.ToString("MMMM yyyy", CultureInfo.InvariantCulture)}",
            receipt.PaidAt);
        doc.AddKeyValue("Customer", receipt.CustomerName);
        if (receipt.MeterNumber is not null)
            doc.AddKeyValue("Meter", receipt.MeterNumber);
        doc.AddKeyValue("Bill ID", receipt.BillId.ToString());
        doc.AddKeyValue("Method", receipt.Method.ToString());
        doc.AddKeyValue("Transaction ID", receipt.TransactionId);
        doc.AddKeyValue("Paid On (UTC)", receipt.PaidAt.ToUniversalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
        doc.AddSectionHeading("Charge Breakdown");
        doc.AddKeyValue("Energy Charge", $"{currency} {receipt.EnergyCharge.ToString("0.00", CultureInfo.InvariantCulture)}");
        doc.AddKeyValue("Fixed Charge", $"{currency} {receipt.FixedCharge.ToString("0.00", CultureInfo.InvariantCulture)}");
        doc.AddKeyValue("Tax", $"{currency} {receipt.Tax.ToString("0.00", CultureInfo.InvariantCulture)}");
        if (receipt.LateFee > 0m)
            doc.AddKeyValue("Late Fee", $"{currency} {receipt.LateFee.ToString("0.00", CultureInfo.InvariantCulture)}");
        doc.AddKeyValue("Total Paid", $"{currency} {receipt.Amount.ToString("0.00", CultureInfo.InvariantCulture)}");
        return File(doc.ToBytes(), "application/pdf", $"receipt-{receipt.TransactionId}.pdf");
    }
}

public sealed record CreatePaymentRequest(
    Guid BillId,
    PaymentMethod Method,
    PaymentSimulationMode? SimulationMode = null);
