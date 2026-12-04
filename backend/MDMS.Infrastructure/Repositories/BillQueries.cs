using MDMS.Application.Bills;
using MDMS.Application.Common;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Repositories;

public sealed class BillQueries(ApplicationDbContext dbContext) : IBillQueries
{
    private static readonly HashSet<string> AllowedSortFields = new(StringComparer.OrdinalIgnoreCase)
    { "billingMonth", "amount", "dueDate", "status" };

    public async Task<PagedResult<BillListItemDto>> GetPagedAsync(
        Guid customerId,
        PagedQuery query,
        BillStatus? status = null,
        CancellationToken cancellationToken = default)
    {
        var sortBy = string.IsNullOrWhiteSpace(query.SortBy) ? "billingMonth" : query.SortBy.Trim();
        if (!AllowedSortFields.Contains(sortBy))
            throw new InvalidPagedQueryException("sortBy", "sortBy must be one of: amount, billingMonth, dueDate, status.");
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

        var descending = sortDir.Equals("desc", StringComparison.OrdinalIgnoreCase);
        var ordered = sortBy.ToLowerInvariant() switch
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
            _ => throw new InvalidPagedQueryException("sortBy", "The requested sortBy field is not allowed.")
        };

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
                bill.PaidOn))
            .ToListAsync(cancellationToken);

        return new PagedResult<BillListItemDto>(items, totalCount, page, pageSize);
    }

    public async Task<BillDetailsDto?> GetByIdAsync(
        Guid id,
        Guid customerId,
        CancellationToken cancellationToken = default)
    {
        var bill = await dbContext.Bills.AsNoTracking()
            .Where(item => item.Id == id && item.CustomerId == customerId)
            .Select(item => new
            {
                item.Id,
                item.BillingMonth,
                UnitsKwh = item.Days.Sum(day => (decimal?)day.Consumption) ?? 0m,
                item.Amount,
                item.DueDate,
                item.Status,
                item.PaidOn
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (bill is null)
            return null;

        var days = await dbContext.BillDays.AsNoTracking()
            .Where(day => day.BillId == id)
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
            days);
    }

    public async Task<BillSummaryDto> GetSummaryAsync(
        Guid customerId,
        CancellationToken cancellationToken = default)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var currentBillingMonth = new DateOnly(today.Year, today.Month, 1);
        var currentMonthBill = await dbContext.Bills.AsNoTracking()
            .Where(bill => bill.CustomerId == customerId && bill.BillingMonth == currentBillingMonth)
            .Select(bill => new CurrentMonthBillDto(bill.Amount, bill.DueDate, bill.Status))
            .SingleOrDefaultAsync(cancellationToken);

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
}
