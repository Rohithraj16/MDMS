using MDMS.Application.Common;
using MDMS.Domain.Enums;

namespace MDMS.Application.Payments;

public interface IPaymentService
{
    Task<PaymentOutcomeDto> PayAsync(Guid billId, Guid customerId, PaymentMethod method, CancellationToken cancellationToken = default);

    Task<PaymentOutcomeDto> PayAsync(
        Guid billId,
        Guid customerId,
        PaymentMethod method,
        PaymentSimulationMode simulationMode,
        CancellationToken cancellationToken = default) =>
        PayAsync(billId, customerId, method, cancellationToken);

    Task<PagedResult<PaymentHistoryItemDto>> GetHistoryAsync(Guid customerId, PagedQuery query, CancellationToken cancellationToken = default);

    Task<PagedResult<PaymentHistoryItemDto>> GetHistoryAsync(
        Guid customerId,
        PagedQuery query,
        PaymentStatus? status,
        PaymentMethod? method,
        CancellationToken cancellationToken = default) =>
        GetHistoryAsync(customerId, query, cancellationToken);

    Task<PaymentReceiptDto?> GetReceiptAsync(Guid paymentId, Guid customerId, CancellationToken cancellationToken = default);
}

public sealed record PaymentOutcomeDto(bool Succeeded, string Message, string TransactionId, PaymentHistoryItemDto? Payment);

public sealed record PaymentHistoryItemDto(
    Guid Id,
    Guid BillId,
    DateOnly BillingMonth,
    decimal Amount,
    PaymentMethod Method,
    PaymentStatus Status,
    string TransactionId,
    DateTimeOffset CreatedAt);

public sealed record PaymentReceiptDto(
    Guid PaymentId,
    Guid BillId,
    Guid CustomerId,
    string CustomerName,
    string? MeterNumber,
    DateOnly BillingMonth,
    decimal Amount,
    PaymentMethod Method,
    string TransactionId,
    DateTimeOffset PaidAt,
    decimal EnergyCharge = 0m,
    decimal FixedCharge = 0m,
    decimal Tax = 0m,
    decimal LateFee = 0m,
    string Currency = "INR");
