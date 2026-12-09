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
    DateTimeOffset? PaidOn,
    Guid? MeterId = null,
    string? MeterNumber = null,
    decimal EnergyCharge = 0m,
    decimal FixedCharge = 0m,
    decimal Tax = 0m,
    decimal LateFee = 0m);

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
    IReadOnlyList<BillDayDto> Days,
    Guid? MeterId = null,
    string? MeterNumber = null,
    decimal EnergyCharge = 0m,
    decimal FixedCharge = 0m,
    decimal Tax = 0m,
    decimal LateFee = 0m);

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

/// <summary>Role-scoped billing list item for Enterprise and Zone Admin management tables.</summary>
public sealed record EnterpriseBillListItemDto(
    Guid Id,
    Guid CustomerId,
    string CustomerName,
    string CustomerEmail,
    Guid? ZoneId,
    string? ZoneName,
    Guid? MeterId,
    string? MeterNumber,
    DateOnly BillingMonth,
    decimal UnitsKwh,
    decimal EnergyCharge,
    decimal FixedCharge,
    decimal Tax,
    decimal LateFee,
    decimal Amount,
    DateOnly DueDate,
    BillStatus Status,
    DateTimeOffset? PaidOn);

/// <summary>Aggregated billing and collection KPIs for overview dashboards and billing page.</summary>
public sealed record BillOverviewDto(
    int TotalBills,
    int PendingCount,
    int PaidCount,
    int OverdueCount,
    decimal TotalBilledAmount,
    decimal CollectedAmount,
    decimal OutstandingAmount,
    decimal OverdueAmount,
    decimal CollectionRatePercent);
