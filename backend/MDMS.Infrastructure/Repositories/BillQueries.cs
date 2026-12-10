using System.Text.Json;
using MDMS.Application.Access;
using MDMS.Application.Bills;
using MDMS.Application.Common;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Repositories;

public sealed class BillQueries(
    ApplicationDbContext dbContext,
    ICurrentUser? currentUser = null) : IBillQueries
{
    public BillQueries(ApplicationDbContext dbContext)
        : this(dbContext, null)
    {
    }

    private static readonly HashSet<string> AllowedSortFields = new(StringComparer.OrdinalIgnoreCase)
    { "billingMonth", "amount", "dueDate", "status", "customerName", "zoneName" };

    public async Task<PagedResult<BillListItemDto>> GetPagedAsync(
        Guid customerId,
        PagedQuery query,
        BillStatus? status = null,
        CancellationToken cancellationToken = default)
    {
        var sortBy = string.IsNullOrWhiteSpace(query.SortBy) ? "billingMonth" : query.SortBy.Trim();
        if (!AllowedSortFields.Contains(sortBy))
            throw new InvalidPagedQueryException("sortBy", "sortBy must be one of: amount, billingMonth, customerName, dueDate, status, zoneName.");
        if (status.HasValue && !Enum.IsDefined(status.Value))
            throw new InvalidPagedQueryException("status", "status is not a supported bill status.");

        var sortDir = string.IsNullOrWhiteSpace(query.SortDir) ? "desc" : query.SortDir.Trim();
        if (!sortDir.Equals("asc", StringComparison.OrdinalIgnoreCase) &&
            !sortDir.Equals("desc", StringComparison.OrdinalIgnoreCase))
            throw new InvalidPagedQueryException("sortDir", "sortDir must be either 'asc' or 'desc'.");

        IQueryable<Bill> bills = dbContext.Bills.AsNoTracking()
            .Where(bill => bill.CustomerId == customerId);
        if (status.HasValue)
            bills = bills.Where(bill => bill.Status == status.Value);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var s = query.Search.Trim().ToLowerInvariant();
            bills = bills.Where(bill =>
                (bill.Meter != null && bill.Meter.MeterNumber.ToLower().Contains(s)));
        }

        var descending = sortDir.Equals("desc", StringComparison.OrdinalIgnoreCase);
        var ordered = ApplyOrder(bills, sortBy, descending);

        var totalCount = await bills.CountAsync(cancellationToken);
        var page = query.Page;
        var pageSize = query.PageSize;
        var skip = (int)Math.Min((long)(page - 1) * pageSize, int.MaxValue);
        var items = await ordered.Skip(skip).Take(pageSize)
            .Select(bill => new BillListItemDto(
                bill.Id,
                bill.BillingMonth,
                bill.Days.Sum(day => (decimal?)day.Consumption) ?? 0m,
                bill.Amount,
                bill.DueDate,
                bill.Status,
                bill.PaidOn,
                bill.MeterId,
                bill.Meter == null ? null : bill.Meter.MeterNumber,
                bill.EnergyCharge,
                bill.FixedCharge,
                bill.Tax,
                bill.LateFee))
            .ToListAsync(cancellationToken);

        return new PagedResult<BillListItemDto>(items, totalCount, page, pageSize);
    }

    public async Task<PagedResult<EnterpriseBillListItemDto>> GetAdminPagedAsync(
        PagedQuery query,
        Guid? zoneId = null,
        DateOnly? billingMonth = null,
        BillStatus? status = null,
        Guid? customerId = null,
        CancellationToken cancellationToken = default)
    {
        var sortBy = string.IsNullOrWhiteSpace(query.SortBy) ? "billingMonth" : query.SortBy.Trim();
        if (!AllowedSortFields.Contains(sortBy))
            throw new InvalidPagedQueryException("sortBy", "sortBy must be one of: amount, billingMonth, customerName, dueDate, status, zoneName.");
        if (status.HasValue && !Enum.IsDefined(status.Value))
            throw new InvalidPagedQueryException("status", "status is not a supported bill status.");

        var sortDir = string.IsNullOrWhiteSpace(query.SortDir) ? "desc" : query.SortDir.Trim();
        if (!sortDir.Equals("asc", StringComparison.OrdinalIgnoreCase) &&
            !sortDir.Equals("desc", StringComparison.OrdinalIgnoreCase))
            throw new InvalidPagedQueryException("sortDir", "sortDir must be either 'asc' or 'desc'.");
        if (query.Search is { Length: > 200 })
            throw new InvalidPagedQueryException("search", "search cannot exceed 200 characters.");

        var bills = ApplyAdminScope(dbContext.Bills.AsNoTracking());
        if (zoneId.HasValue && currentUser?.Role != Role.ZoneAdmin)
            bills = bills.Where(bill => bill.Customer!.ZoneId == zoneId.Value);
        if (billingMonth.HasValue)
        {
            var monthStart = new DateOnly(billingMonth.Value.Year, billingMonth.Value.Month, 1);
            bills = bills.Where(bill => bill.BillingMonth == monthStart);
        }
        if (status.HasValue)
            bills = bills.Where(bill => bill.Status == status.Value);
        if (customerId.HasValue)
            bills = bills.Where(bill => bill.CustomerId == customerId.Value);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var s = query.Search.Trim().ToLowerInvariant();
            bills = bills.Where(bill =>
                bill.Customer!.Name.ToLower().Contains(s) ||
                bill.Customer.Email.ToLower().Contains(s) ||
                (bill.Meter != null && bill.Meter.MeterNumber.ToLower().Contains(s)) ||
                (bill.Customer.Zone != null && bill.Customer.Zone.Name.ToLower().Contains(s)));
        }

        var descending = sortDir.Equals("desc", StringComparison.OrdinalIgnoreCase);
        var ordered = ApplyOrder(bills, sortBy, descending);

        var totalCount = await bills.CountAsync(cancellationToken);
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);
        var skip = (int)Math.Min((long)(page - 1) * pageSize, int.MaxValue);
        var items = await ordered.Skip(skip).Take(pageSize)
            .Select(bill => new EnterpriseBillListItemDto(
                bill.Id,
                bill.CustomerId,
                bill.Customer!.Name,
                bill.Customer.Email,
                bill.Customer.ZoneId,
                bill.Customer.Zone != null ? bill.Customer.Zone.Name : null,
                bill.MeterId,
                bill.Meter != null ? bill.Meter.MeterNumber : null,
                bill.BillingMonth,
                bill.Days.Sum(day => (decimal?)day.Consumption) ?? 0m,
                bill.EnergyCharge,
                bill.FixedCharge,
                bill.Tax,
                bill.LateFee,
                bill.Amount,
                bill.DueDate,
                bill.Status,
                bill.PaidOn))
            .ToListAsync(cancellationToken);

        return new PagedResult<EnterpriseBillListItemDto>(items, totalCount, page, pageSize);
    }

    public Task<BillDetailsDto?> GetByIdAsync(
        Guid id,
        Guid customerId,
        CancellationToken cancellationToken = default) =>
        GetBillDetailsCoreAsync(dbContext.Bills.AsNoTracking().Where(item => item.Id == id && item.CustomerId == customerId), id, cancellationToken);

    public Task<BillDetailsDto?> GetAccessibleByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var query = ApplyAdminScope(dbContext.Bills.AsNoTracking()).Where(item => item.Id == id);
        return GetBillDetailsCoreAsync(query, id, cancellationToken);
    }

    public async Task<BillSummaryDto> GetSummaryAsync(
        Guid customerId,
        CancellationToken cancellationToken = default)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var currentBillingMonth = new DateOnly(today.Year, today.Month, 1);
        var currentMonthBills = await dbContext.Bills.AsNoTracking()
            .Where(bill => bill.CustomerId == customerId && bill.BillingMonth == currentBillingMonth)
            .Select(bill => new { bill.Amount, bill.DueDate, bill.Status })
            .ToListAsync(cancellationToken);
        CurrentMonthBillDto? currentMonthBill = currentMonthBills.Count == 0
            ? null
            : new CurrentMonthBillDto(
                currentMonthBills.Sum(bill => bill.Amount),
                currentMonthBills.Min(bill => bill.DueDate),
                currentMonthBills.Any(bill => bill.Status == BillStatus.Overdue)
                    ? BillStatus.Overdue
                    : currentMonthBills.All(bill => bill.Status == BillStatus.Paid)
                        ? BillStatus.Paid
                        : BillStatus.Pending);

        var outstandingBalance = await dbContext.Bills.AsNoTracking()
            .Where(bill => bill.CustomerId == customerId &&
                (bill.Status == BillStatus.Pending || bill.Status == BillStatus.Overdue))
            .SumAsync(bill => (decimal?)bill.Amount, cancellationToken) ?? 0m;

        var lastPayment = await dbContext.Bills.AsNoTracking()
            .Where(bill => bill.CustomerId == customerId &&
                bill.Status == BillStatus.Paid && bill.PaidOn.HasValue)
            .OrderByDescending(bill => bill.PaidOn)
            .Select(bill => new LastPaymentDto(bill.Amount, bill.PaidOn!.Value))
            .FirstOrDefaultAsync(cancellationToken);

        return new BillSummaryDto(currentMonthBill, outstandingBalance, lastPayment);
    }

    public async Task<BillOverviewDto> GetOverviewAsync(
        Guid? zoneId = null,
        DateOnly? billingMonth = null,
        CancellationToken cancellationToken = default)
    {
        var bills = ApplyAdminScope(dbContext.Bills.AsNoTracking());
        if (zoneId.HasValue && currentUser?.Role != Role.ZoneAdmin)
            bills = bills.Where(bill => bill.Customer!.ZoneId == zoneId.Value);
        if (billingMonth.HasValue)
        {
            var monthStart = new DateOnly(billingMonth.Value.Year, billingMonth.Value.Month, 1);
            bills = bills.Where(bill => bill.BillingMonth == monthStart);
        }

        var agg = await bills
            .GroupBy(_ => 1)
            .Select(group => new
            {
                TotalBills = group.Count(),
                PendingCount = group.Count(b => b.Status == BillStatus.Pending),
                PaidCount = group.Count(b => b.Status == BillStatus.Paid),
                OverdueCount = group.Count(b => b.Status == BillStatus.Overdue),
                TotalBilledAmount = group.Sum(b => (decimal?)b.Amount) ?? 0m,
                CollectedAmount = group.Where(b => b.Status == BillStatus.Paid).Sum(b => (decimal?)b.Amount) ?? 0m,
                OutstandingAmount = group.Where(b => b.Status == BillStatus.Pending || b.Status == BillStatus.Overdue).Sum(b => (decimal?)b.Amount) ?? 0m,
                OverdueAmount = group.Where(b => b.Status == BillStatus.Overdue).Sum(b => (decimal?)b.Amount) ?? 0m
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (agg is null)
            return new BillOverviewDto(0, 0, 0, 0, 0m, 0m, 0m, 0m, 0m);

        var collectionRate = agg.TotalBilledAmount > 0m
            ? decimal.Round(agg.CollectedAmount / agg.TotalBilledAmount * 100m, 1, MidpointRounding.AwayFromZero)
            : 0m;

        return new BillOverviewDto(
            agg.TotalBills,
            agg.PendingCount,
            agg.PaidCount,
            agg.OverdueCount,
            agg.TotalBilledAmount,
            agg.CollectedAmount,
            agg.OutstandingAmount,
            agg.OverdueAmount,
            collectionRate);
    }

    public async Task<IReadOnlyList<BillGenerationRunDto>> GetGenerationHistoryAsync(
        int count = 20,
        CancellationToken cancellationToken = default)
    {
        var takeCount = Math.Clamp(count, 1, 100);
        var runs = await dbContext.BillGenerationRuns.AsNoTracking()
            .OrderByDescending(run => run.GeneratedAt)
            .Take(takeCount)
            .Select(run => new
            {
                run.Id,
                run.BillingMonth,
                run.EligibleCount,
                run.GeneratedCount,
                run.ExistingCount,
                run.SkippedCount,
                run.SkippedMetersJson,
                run.TriggeredByUserId,
                TriggeredByName = run.TriggeredByUser != null ? run.TriggeredByUser.Name : "Scheduled Job",
                run.GeneratedAt
            })
            .ToListAsync(cancellationToken);

        return runs.Select(run => new BillGenerationRunDto(
            run.Id,
            run.BillingMonth,
            run.EligibleCount,
            run.GeneratedCount,
            run.ExistingCount,
            run.SkippedCount,
            DeserializeSkipped(run.SkippedMetersJson),
            run.TriggeredByUserId,
            run.TriggeredByName,
            run.GeneratedAt)).ToList();
    }

    private async Task<BillDetailsDto?> GetBillDetailsCoreAsync(
        IQueryable<Bill> query,
        Guid billId,
        CancellationToken cancellationToken)
    {
        var bill = await query
            .Select(item => new
            {
                item.Id,
                item.BillingMonth,
                UnitsKwh = item.Days.Sum(day => (decimal?)day.Consumption) ?? 0m,
                item.Amount,
                item.DueDate,
                item.Status,
                item.PaidOn,
                item.MeterId,
                MeterNumber = item.Meter == null ? null : item.Meter.MeterNumber,
                item.EnergyCharge,
                item.FixedCharge,
                item.Tax,
                item.LateFee
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (bill is null)
            return null;

        var days = await dbContext.BillDays.AsNoTracking()
            .Where(day => day.BillId == billId)
            .OrderBy(day => day.Date)
            .ThenBy(day => day.Id)
            .Select(day => new BillDayDto(day.Date, day.Reading, day.Consumption, day.Cost))
            .ToListAsync(cancellationToken);

        return new BillDetailsDto(
            bill.Id,
            bill.BillingMonth,
            bill.UnitsKwh,
            bill.Amount,
            bill.DueDate,
            bill.Status,
            bill.PaidOn,
            days,
            bill.MeterId,
            bill.MeterNumber,
            bill.EnergyCharge,
            bill.FixedCharge,
            bill.Tax,
            bill.LateFee);
    }

    private IQueryable<Bill> ApplyAdminScope(IQueryable<Bill> query)
    {
        if (currentUser is null || currentUser.Role == Role.Enterprise)
            return query;
        if (currentUser.Role == Role.ZoneAdmin && currentUser.ZoneId.HasValue)
            return query.Where(bill => bill.Customer!.ZoneId == currentUser.ZoneId.Value);
        if (currentUser.UserId is Guid userId)
            return query.Where(bill => bill.CustomerId == userId);
        return query.Where(_ => false);
    }

    private static IOrderedQueryable<Bill> ApplyOrder(IQueryable<Bill> bills, string sortBy, bool descending) =>
        sortBy.ToLowerInvariant() switch
        {
            "billingmonth" => descending
                ? bills.OrderByDescending(bill => bill.BillingMonth).ThenBy(bill => bill.Id)
                : bills.OrderBy(bill => bill.BillingMonth).ThenBy(bill => bill.Id),
            "amount" => descending
                ? bills.OrderByDescending(bill => bill.Amount).ThenBy(bill => bill.Id)
                : bills.OrderBy(bill => bill.Amount).ThenBy(bill => bill.Id),
            "duedate" => descending
                ? bills.OrderByDescending(bill => bill.DueDate).ThenBy(bill => bill.Id)
                : bills.OrderBy(bill => bill.DueDate).ThenBy(bill => bill.Id),
            "status" => descending
                ? bills.OrderByDescending(bill => bill.Status).ThenBy(bill => bill.Id)
                : bills.OrderBy(bill => bill.Status).ThenBy(bill => bill.Id),
            "customername" => descending
                ? bills.OrderByDescending(bill => bill.Customer!.Name).ThenBy(bill => bill.Id)
                : bills.OrderBy(bill => bill.Customer!.Name).ThenBy(bill => bill.Id),
            "zonename" => descending
                ? bills.OrderByDescending(bill => bill.Customer!.Zone!.Name).ThenBy(bill => bill.Id)
                : bills.OrderBy(bill => bill.Customer!.Zone!.Name).ThenBy(bill => bill.Id),
            _ => throw new InvalidPagedQueryException("sortBy", "The requested sortBy field is not allowed.")
        };

    private static IReadOnlyList<SkippedMeterDto> DeserializeSkipped(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return Array.Empty<SkippedMeterDto>();
        try
        {
            return JsonSerializer.Deserialize<List<SkippedMeterDto>>(json) ?? [];
        }
        catch
        {
            return Array.Empty<SkippedMeterDto>();
        }
    }
}
