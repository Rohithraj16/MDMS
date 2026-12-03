using MDMS.Domain.Enums;

namespace MDMS.Application.Bills;

/// <summary>Bill summary fields returned in a customer bill list.</summary>
public sealed record BillListItemDto(
    Guid Id,
    DateOnly BillingMonth,
    decimal UnitsKwh,
    decimal Amount,
    DateOnly DueDate,
    BillStatus Status,
    DateTimeOffset? PaidOn);

/// <summary>A daily reading and charge included in a bill.</summary>
public sealed record BillDayDto(
    DateOnly Date,
    decimal Reading,
    decimal Consumption,
    decimal Cost);

/// <summary>A bill and its daily readings.</summary>
public sealed record BillDetailsDto(
    Guid Id,
    DateOnly BillingMonth,
    decimal UnitsKwh,
    decimal Amount,
    DateOnly DueDate,
    BillStatus Status,
    DateTimeOffset? PaidOn,
    IReadOnlyList<BillDayDto> Days);

/// <summary>The current month's bill details shown on a customer dashboard.</summary>
public sealed record CurrentMonthBillDto(
    decimal Amount,
    DateOnly DueDate,
    BillStatus Status);

/// <summary>The most recent payment shown on a customer dashboard.</summary>
public sealed record LastPaymentDto(
    decimal Amount,
    DateTimeOffset PaidOn);

/// <summary>Billing totals and recent activity for a customer dashboard.</summary>
public sealed record BillSummaryDto(
    CurrentMonthBillDto? CurrentMonthBill,
    decimal OutstandingBalance,
    LastPaymentDto? LastPayment);
