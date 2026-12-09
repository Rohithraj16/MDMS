using System.Globalization;
using MDMS.Application.Bills;
using MDMS.Application.Common;
using MDMS.Application.Dashboards;
using MDMS.Application.Payments;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Repositories;

public sealed class DashboardQueries(ApplicationDbContext dbContext, TimeProvider timeProvider) : IDashboardQueries
{
    public async Task<EndUserDashboardDto?> GetEndUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var user = await dbContext.DomainUsers.AsNoTracking()
            .Where(item => item.Id == userId)
            .Select(item => new { item.Name, ZoneName = item.Zone == null ? null : item.Zone.Name })
            .SingleOrDefaultAsync(cancellationToken);
        if (user is null)
            return null;

        var now = timeProvider.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var todayStart = ReadingConsumptionQuery.UtcMidnight(today);
        var tomorrowStart = ReadingConsumptionQuery.UtcMidnight(today.AddDays(1));
        var currentConsumption = await ReadingConsumptionQuery.Create(
                dbContext,
                todayStart,
                tomorrowStart,
                (reading, previousValue) => new
                {
                    ConsumptionKwh = reading.Value - previousValue!.Value
                },
                now,
                userId: userId)
            .SumAsync(row => (decimal?)row.ConsumptionKwh, cancellationToken);

        var latestReading = await dbContext.MeterReadings.AsNoTracking()
            .Where(reading => reading.Meter!.OwnerUserId == userId && reading.Timestamp <= now)
            .OrderByDescending(reading => reading.Timestamp)
            .Select(reading => new { reading.Timestamp, reading.Value, reading.Meter!.MeterNumber })
            .FirstOrDefaultAsync(cancellationToken);

        var currentMonth = new DateOnly(today.Year, today.Month, 1);
        var currentBills = await dbContext.Bills.AsNoTracking()
            .Where(bill => bill.CustomerId == userId && bill.BillingMonth == currentMonth)
            .Select(bill => new { bill.Amount, bill.DueDate })
            .ToListAsync(cancellationToken);
        var nextUnpaidDueDate = await dbContext.Bills.AsNoTracking()
            .Where(bill => bill.CustomerId == userId &&
                (bill.Status == BillStatus.Pending || bill.Status == BillStatus.Overdue))
            .OrderBy(bill => bill.DueDate)
            .Select(bill => (DateOnly?)bill.DueDate)
            .FirstOrDefaultAsync(cancellationToken);
        var outstandingBalance = await dbContext.Bills.AsNoTracking()
            .Where(bill => bill.CustomerId == userId &&
                (bill.Status == BillStatus.Pending || bill.Status == BillStatus.Overdue))
            .SumAsync(bill => (decimal?)bill.Amount, cancellationToken) ?? 0m;
        var lastPayment = await dbContext.Payments.AsNoTracking()
            .Where(payment => payment.Bill!.CustomerId == userId && payment.Status == PaymentStatus.Succeeded)
            .OrderByDescending(payment => payment.CreatedAt)
            .Select(payment => new { payment.Amount, PaidOn = payment.CreatedAt })
            .FirstOrDefaultAsync(cancellationToken);
        if (lastPayment is null)
            lastPayment = await dbContext.Bills.AsNoTracking()
                .Where(bill => bill.CustomerId == userId && bill.Status == BillStatus.Paid && bill.PaidOn.HasValue)
                .OrderByDescending(bill => bill.PaidOn)
                .Select(bill => new { bill.Amount, PaidOn = bill.PaidOn!.Value })
                .FirstOrDefaultAsync(cancellationToken);

        var userMeters = await dbContext.Meters.AsNoTracking()
            .Where(meter => meter.OwnerUserId == userId)
            .OrderBy(meter => meter.MeterNumber)
            .Select(meter => new
            {
                meter.Id,
                meter.MeterNumber,
                ZoneName = meter.Zone != null ? meter.Zone.Name : string.Empty,
                meter.Status,
                meter.TariffCategory,
                meter.LastReading,
                meter.DeactivatedReason,
                LastReadingAt = dbContext.MeterReadings
                    .Where(r => r.MeterId == meter.Id && r.Timestamp <= now)
                    .Max(r => (DateTimeOffset?)r.Timestamp)
            })
            .ToListAsync(cancellationToken);

        var meters = userMeters
            .Select(m => new DashboardMeterStatusDto(
                m.Id, m.MeterNumber, m.ZoneName, m.Status, m.TariffCategory, m.LastReading, m.LastReadingAt, m.DeactivatedReason))
            .ToList();
        var activeMeterCount = userMeters.Count(m => m.Status == MeterStatus.Active);
        var unreadAlertCount = await dbContext.Notifications.AsNoTracking()
            .CountAsync(notification => notification.UserId == userId && !notification.IsRead, cancellationToken);
        var openMeterAlertCount = await dbContext.Alerts.AsNoTracking()
            .CountAsync(alert => alert.Meter!.OwnerUserId == userId && alert.Status != AlertStatus.Resolved, cancellationToken);
        var openTicketCount = await dbContext.SupportTickets.AsNoTracking()
            .CountAsync(ticket => ticket.UserId == userId &&
                (ticket.Status == SupportTicketStatus.Open || ticket.Status == SupportTicketStatus.InProgress), cancellationToken);
        var currentMonthUsage = await ReadingConsumptionQuery.Create(dbContext,
                ReadingConsumptionQuery.UtcMidnight(currentMonth), now.AddTicks(1),
                (reading, previous) => reading.Value - previous!.Value, now, userId: userId)
            .SumAsync(value => (decimal?)value, cancellationToken);

        var recentBills = await dbContext.Bills.AsNoTracking()
            .Where(bill => bill.CustomerId == userId)
            .OrderByDescending(bill => bill.BillingMonth)
            .ThenByDescending(bill => bill.DueDate)
            .Take(5)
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

        var recentPayments = await dbContext.Payments.AsNoTracking()
            .Where(payment => payment.Bill!.CustomerId == userId)
            .OrderByDescending(payment => payment.CreatedAt)
            .Take(5)
            .Select(payment => new PaymentHistoryItemDto(
                payment.Id,
                payment.BillId,
                payment.Bill!.BillingMonth,
                payment.Amount,
                payment.Method,
                payment.Status,
                payment.TransactionId,
                payment.CreatedAt))
            .ToListAsync(cancellationToken);

        var recentNotifications = await dbContext.Notifications.AsNoTracking()
            .Where(n => n.UserId == userId)
            .OrderByDescending(n => n.CreatedAt)
            .Take(5)
            .Select(n => new DashboardNotificationItemDto(n.Id, n.Type, n.Message, n.IsRead, n.CreatedAt))
            .ToListAsync(cancellationToken);

        var recentAlerts = await dbContext.Alerts.AsNoTracking()
            .Where(a => a.Meter!.OwnerUserId == userId)
            .OrderByDescending(a => a.CreatedAt)
            .Take(5)
            .Select(a => new DashboardAlertItemDto(a.Id, a.Meter!.MeterNumber, a.Type, a.Severity, a.Status, a.Details, a.CreatedAt))
            .ToListAsync(cancellationToken);

        return new EndUserDashboardDto(
            user.Name,
            user.ZoneName,
            today,
            latestReading?.Timestamp,
            latestReading?.MeterNumber,
            currentConsumption,
            currentBills.Count == 0 ? null : currentBills.Sum(item => item.Amount),
            nextUnpaidDueDate ?? (currentBills.Count == 0 ? null : currentBills.Min(item => item.DueDate)),
            outstandingBalance,
            lastPayment?.Amount,
            lastPayment?.PaidOn,
            activeMeterCount,
            unreadAlertCount,
            currentMonthUsage ?? 0m,
            latestReading?.Value,
            openMeterAlertCount,
            openTicketCount,
            meters,
            recentBills,
            recentPayments,
            recentNotifications,
            recentAlerts);
    }

    public async Task<ZoneDashboardDto?> GetZoneAsync(
        Guid zoneId,
        CancellationToken cancellationToken = default)
    {
        var zoneInfo = await dbContext.Zones.AsNoTracking()
            .Where(zone => zone.Id == zoneId)
            .Select(zone => new { zone.Id, AdminName = zone.AdminUser != null ? zone.AdminUser.Name : null })
            .SingleOrDefaultAsync(cancellationToken);
        if (zoneInfo is null)
            return null;

        var now = timeProvider.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var monthEnd = monthStart.AddMonths(1);
        var meterStatusCounts = await dbContext.Meters.AsNoTracking()
            .Where(meter => meter.ZoneId == zoneId)
            .GroupBy(meter => meter.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        var activeMeterCount = meterStatusCounts.Where(x => x.Status == MeterStatus.Active).Sum(x => x.Count);
        var inactiveMeterCount = meterStatusCounts.Where(x => x.Status == MeterStatus.Inactive).Sum(x => x.Count);
        var faultyOrRetiredCount = meterStatusCounts.Where(x => x.Status is MeterStatus.Faulty or MeterStatus.Retired).Sum(x => x.Count);
        var totalMeters = activeMeterCount + inactiveMeterCount + faultyOrRetiredCount;

        var monthlyUsageRows = await ReadingConsumptionQuery.Create(
                dbContext,
                ReadingConsumptionQuery.UtcMidnight(monthStart),
                ReadingConsumptionQuery.UtcMidnight(monthEnd),
                (reading, previousValue) => new
                {
                    reading.MeterId,
                    ZoneId = reading.Meter!.ZoneId,
                    reading.Timestamp,
                    ConsumptionKwh = reading.Value - previousValue!.Value
                },
                now,
                activeMetersOnly: true)
            .ToListAsync(cancellationToken);

        var meterAverages = monthlyUsageRows
            .GroupBy(usage => new { usage.ZoneId, usage.MeterId, Date = usage.Timestamp.UtcDateTime.Date })
            .Select(group => new
            {
                group.Key.ZoneId,
                group.Key.MeterId,
                ConsumptionKwh = group.Sum(usage => usage.ConsumptionKwh)
            })
            .GroupBy(usage => new { usage.ZoneId, usage.MeterId })
            .Select(group => new
            {
                group.Key.ZoneId,
                group.Key.MeterId,
                AverageDailyConsumptionKwh = group.Average(usage => usage.ConsumptionKwh)
            })
            .ToList();

        var zoneMeterAverages = meterAverages.Where(usage => usage.ZoneId == zoneId).ToList();
        decimal? zoneAverage = zoneMeterAverages.Count == 0
            ? null
            : zoneMeterAverages.Average(usage => usage.AverageDailyConsumptionKwh);
        decimal? enterpriseAverage = meterAverages.Count == 0
            ? null
            : meterAverages.Average(usage => usage.AverageDailyConsumptionKwh);
        decimal? averageUsagePercent = enterpriseAverage is > 0m && zoneAverage.HasValue
            ? (zoneAverage.Value - enterpriseAverage.Value) / enterpriseAverage.Value * 100m
            : null;
        var pendingAlertCount = await dbContext.Alerts.AsNoTracking()
            .CountAsync(alert => alert.ZoneId == zoneId && alert.Status == AlertStatus.Open, cancellationToken);
        var totalCustomers = await dbContext.DomainUsers.AsNoTracking()
            .CountAsync(user => user.ZoneId == zoneId && user.Role == Role.EndUser, cancellationToken);
        var zoneConsumptionRows = await ReadingConsumptionQuery.Create(dbContext,
                ReadingConsumptionQuery.UtcMidnight(monthStart), ReadingConsumptionQuery.UtcMidnight(monthEnd),
                (reading, previous) => reading.Value - previous!.Value, now, zoneId: zoneId)
            .ToListAsync(cancellationToken);
        var totalConsumption = zoneConsumptionRows.Sum();
        var zoneBillTotals = await dbContext.Bills.AsNoTracking()
            .Where(bill => bill.Customer!.ZoneId == zoneId)
            .GroupBy(_ => 1)
            .Select(group => new
            {
                TotalBills = group.Count(),
                TotalBilled = group.Sum(bill => (decimal?)bill.Amount) ?? 0m,
                Collected = group.Where(bill => bill.Status == BillStatus.Paid).Sum(bill => (decimal?)bill.Amount) ?? 0m,
                Outstanding = group.Where(bill => bill.Status == BillStatus.Pending || bill.Status == BillStatus.Overdue)
                    .Sum(bill => (decimal?)bill.Amount) ?? 0m
            }).SingleOrDefaultAsync(cancellationToken);
        var criticalAlerts = await dbContext.Alerts.AsNoTracking()
            .CountAsync(alert => alert.ZoneId == zoneId && alert.Severity == AlertSeverity.Critical && alert.Status != AlertStatus.Resolved, cancellationToken);

        var overdueRows = await dbContext.Bills.AsNoTracking()
            .Where(bill => bill.Customer!.ZoneId == zoneId && bill.Status == BillStatus.Overdue)
            .GroupBy(bill => new { bill.CustomerId, bill.Customer!.Name, bill.Customer.Email })
            .Select(g => new
            {
                g.Key.CustomerId,
                CustomerName = g.Key.Name,
                g.Key.Email,
                OverdueBillCount = g.Count(),
                OverdueAmount = g.Sum(b => (decimal?)b.Amount) ?? 0m,
                EarliestDueDate = g.Min(b => b.DueDate)
            })
            .ToListAsync(cancellationToken);
        var overdueCustomers = overdueRows
            .OrderByDescending(x => x.OverdueAmount)
            .ThenBy(x => x.EarliestDueDate)
            .Take(5)
            .Select(x => new DashboardOverdueCustomerDto(
                x.CustomerId, x.CustomerName, x.Email, x.OverdueBillCount, x.OverdueAmount, x.EarliestDueDate))
            .ToList();

        var recentAlerts = await dbContext.Alerts.AsNoTracking()
            .Where(alert => alert.ZoneId == zoneId && alert.Status != AlertStatus.Resolved)
            .OrderByDescending(alert => alert.Severity)
            .ThenByDescending(alert => alert.CreatedAt)
            .Take(5)
            .Select(alert => new CriticalAlertDto(
                alert.Id, alert.CreatedAt, alert.Severity, alert.Status, alert.Zone!.Name, alert.Meter!.MeterNumber))
            .ToListAsync(cancellationToken);

        var recentActivity = await dbContext.AuditLogs.AsNoTracking()
            .Where(log => log.User != null && log.User.ZoneId == zoneId)
            .OrderByDescending(log => log.Timestamp)
            .Take(8)
            .Select(log => new DashboardActivityItemDto(
                log.Id, log.Action, log.User != null ? log.User.Name : "System", log.Resource, log.Status, log.Timestamp))
            .ToListAsync(cancellationToken);

        var lastSyncedAt = await dbContext.MeterReadings.AsNoTracking()
            .Where(reading => reading.Meter!.ZoneId == zoneId && reading.Timestamp <= now)
            .MaxAsync(reading => (DateTimeOffset?)reading.Timestamp, cancellationToken);

        var totalBilled = zoneBillTotals?.TotalBilled ?? 0m;
        var collected = zoneBillTotals?.Collected ?? 0m;
        var collectionRate = totalBilled > 0m
            ? decimal.Round(collected / totalBilled * 100m, 1, MidpointRounding.AwayFromZero)
            : 0m;

        return new ZoneDashboardDto(
            activeMeterCount,
            zoneAverage,
            enterpriseAverage,
            averageUsagePercent,
            pendingAlertCount,
            totalCustomers,
            totalMeters,
            totalConsumption,
            zoneBillTotals?.TotalBills ?? 0,
            zoneBillTotals?.Outstanding ?? 0m,
            criticalAlerts,
            zoneInfo.AdminName,
            inactiveMeterCount,
            faultyOrRetiredCount,
            collected,
            collectionRate,
            overdueRows.Count,
            lastSyncedAt,
            overdueCustomers,
            recentAlerts,
            recentActivity);
    }

    public Task<EnterpriseDashboardDto> GetEnterpriseAsync(
        CancellationToken cancellationToken = default) =>
        GetEnterpriseAsync(ConsumptionRange.Month, null, cancellationToken);

    public Task<EnterpriseDashboardDto> GetEnterpriseAsync(
        ConsumptionRange range,
        CancellationToken cancellationToken = default) =>
        GetEnterpriseAsync(range, null, cancellationToken);

    public async Task<EnterpriseDashboardDto> GetEnterpriseAsync(
        ConsumptionRange range,
        Guid? adminUserId,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(range))
            throw new InvalidPagedQueryException("range", "range must be day, week, month, or year.");

        var now = timeProvider.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var (from, toExclusive) = GetConsumptionRange(range, today);
        var totalZones = await dbContext.Zones.AsNoTracking().CountAsync(cancellationToken);
        var totalMeters = await dbContext.Meters.AsNoTracking().CountAsync(cancellationToken);
        var activeMeters = await dbContext.Meters.AsNoTracking().CountAsync(m => m.Status == MeterStatus.Active, cancellationToken);
        var totalCustomers = await dbContext.DomainUsers.AsNoTracking().CountAsync(u => u.Role == Role.EndUser, cancellationToken);
        var pendingApprovalCount = await dbContext.ProfileChangeRequests.AsNoTracking().CountAsync(r => r.Status == ProfileChangeStatus.Pending, cancellationToken);
        var openTicketCount = await dbContext.SupportTickets.AsNoTracking()
            .CountAsync(t => t.Status == SupportTicketStatus.Open || t.Status == SupportTicketStatus.InProgress, cancellationToken);
        var criticalAlertCount = await dbContext.Alerts.AsNoTracking()
            .CountAsync(alert =>
                alert.Severity == AlertSeverity.Critical && alert.Status != AlertStatus.Resolved,
                cancellationToken);
        var adminName = adminUserId.HasValue
            ? await dbContext.DomainUsers.AsNoTracking()
                .Where(u => u.Id == adminUserId.Value)
                .Select(u => u.Name)
                .SingleOrDefaultAsync(cancellationToken)
            : null;
        var billingTotals = await dbContext.Bills.AsNoTracking()
            .GroupBy(_ => 1)
            .Select(group => new
            {
                Bills = group.Count(),
                TotalBilled = group.Sum(bill => (decimal?)bill.Amount) ?? 0m,
                Collected = group.Where(bill => bill.Status == BillStatus.Paid).Sum(bill => (decimal?)bill.Amount) ?? 0m,
                Outstanding = group.Where(bill => bill.Status == BillStatus.Pending || bill.Status == BillStatus.Overdue)
                    .Sum(bill => (decimal?)bill.Amount) ?? 0m
            }).SingleOrDefaultAsync(cancellationToken);
        var paymentTotals = await dbContext.Payments.AsNoTracking()
            .Where(payment => payment.Status == PaymentStatus.Succeeded)
            .GroupBy(_ => 1)
            .Select(group => new { Amount = group.Sum(payment => (decimal?)payment.Amount) ?? 0m, Count = group.Count() })
            .SingleOrDefaultAsync(cancellationToken);

        var usageByZone = await ReadingConsumptionQuery.Create(
                dbContext,
                ReadingConsumptionQuery.UtcMidnight(from),
                ReadingConsumptionQuery.UtcMidnight(toExclusive),
                (reading, previousValue) => new
                {
                    ZoneId = reading.Meter!.ZoneId,
                    ConsumptionKwh = reading.Value - previousValue!.Value
                },
                now)
            .GroupBy(row => row.ZoneId)
            .Select(group => new { ZoneId = group.Key, TotalKwh = group.Sum(row => row.ConsumptionKwh) })
            .ToDictionaryAsync(item => item.ZoneId, item => item.TotalKwh, cancellationToken);

        var zones = await dbContext.Zones.AsNoTracking()
            .OrderBy(zone => zone.Name)
            .ThenBy(zone => zone.Id)
            .Select(zone => new
            {
                zone.Id,
                zone.Name,
                CustomerCount = zone.Users.Count(u => u.Role == Role.EndUser),
                MeterCount = zone.Meters.Count(),
                ActiveMeterCount = zone.Meters.Count(m => m.Status == MeterStatus.Active),
                CriticalAlerts = zone.Alerts.Count(a => a.Severity == AlertSeverity.Critical && a.Status != AlertStatus.Resolved)
            })
            .ToListAsync(cancellationToken);

        var zoneBillingList = await dbContext.Bills.AsNoTracking()
            .Where(b => b.Customer!.ZoneId.HasValue)
            .GroupBy(b => b.Customer!.ZoneId!.Value)
            .Select(g => new
            {
                ZoneId = g.Key,
                BilledAmount = g.Sum(b => (decimal?)b.Amount) ?? 0m,
                CollectedAmount = g.Where(b => b.Status == BillStatus.Paid).Sum(b => (decimal?)b.Amount) ?? 0m,
                OutstandingAmount = g.Where(b => b.Status == BillStatus.Pending || b.Status == BillStatus.Overdue).Sum(b => (decimal?)b.Amount) ?? 0m
            })
            .ToDictionaryAsync(x => x.ZoneId, cancellationToken);

        var zonePerformance = zones.Select(zone =>
        {
            var billing = zoneBillingList.GetValueOrDefault(zone.Id);
            var billed = billing?.BilledAmount ?? 0m;
            var collected = billing?.CollectedAmount ?? 0m;
            var outstanding = billing?.OutstandingAmount ?? 0m;
            var rate = billed > 0m ? decimal.Round(collected / billed * 100m, 1, MidpointRounding.AwayFromZero) : 0m;
            return new EnterpriseZonePerformanceDto(
                zone.Id,
                zone.Name,
                zone.CustomerCount,
                zone.MeterCount,
                zone.ActiveMeterCount,
                usageByZone.GetValueOrDefault(zone.Id, 0m),
                billed,
                collected,
                outstanding,
                rate,
                zone.CriticalAlerts);
        }).ToList();

        var consumptionPerZone = zones
            .Select(zone => new ZoneConsumptionDto(
                zone.Id,
                zone.Name,
                usageByZone.GetValueOrDefault(zone.Id, 0m)))
            .ToList();

        var recentCriticalAlerts = await dbContext.Alerts.AsNoTracking()
            .Where(alert => alert.Severity == AlertSeverity.Critical &&
                alert.Status != AlertStatus.Resolved)
            .OrderByDescending(alert => alert.CreatedAt)
            .ThenBy(alert => alert.Id)
            .Take(5)
            .Select(alert => new CriticalAlertDto(
                alert.Id,
                alert.CreatedAt,
                alert.Severity,
                alert.Status,
                alert.Zone!.Name,
                alert.Meter!.MeterNumber))
            .ToListAsync(cancellationToken);

        var overdueRows = await dbContext.Bills.AsNoTracking()
            .Where(bill => bill.Status == BillStatus.Overdue)
            .GroupBy(bill => new { bill.CustomerId, bill.Customer!.Name, bill.Customer.Email })
            .Select(g => new
            {
                g.Key.CustomerId,
                CustomerName = g.Key.Name,
                g.Key.Email,
                OverdueBillCount = g.Count(),
                OverdueAmount = g.Sum(b => (decimal?)b.Amount) ?? 0m,
                EarliestDueDate = g.Min(b => b.DueDate)
            })
            .ToListAsync(cancellationToken);
        var overdueCustomers = overdueRows
            .OrderByDescending(x => x.OverdueAmount)
            .ThenBy(x => x.EarliestDueDate)
            .Take(5)
            .Select(x => new DashboardOverdueCustomerDto(
                x.CustomerId, x.CustomerName, x.Email, x.OverdueBillCount, x.OverdueAmount, x.EarliestDueDate))
            .ToList();

        var recentActivity = await dbContext.AuditLogs.AsNoTracking()
            .OrderByDescending(log => log.Timestamp)
            .Take(8)
            .Select(log => new DashboardActivityItemDto(
                log.Id, log.Action, log.User != null ? log.User.Name : "System", log.Resource, log.Status, log.Timestamp))
            .ToListAsync(cancellationToken);

        var lastSyncedAt = await dbContext.MeterReadings.AsNoTracking()
            .Where(reading => reading.Timestamp <= now)
            .MaxAsync(reading => (DateTimeOffset?)reading.Timestamp, cancellationToken);

        var enterpriseBilled = billingTotals?.TotalBilled ?? 0m;
        var enterpriseCollected = billingTotals?.Collected ?? 0m;
        var enterpriseRate = enterpriseBilled > 0m
            ? decimal.Round(enterpriseCollected / enterpriseBilled * 100m, 1, MidpointRounding.AwayFromZero)
            : 0m;

        return new EnterpriseDashboardDto(
            totalZones,
            totalMeters,
            criticalAlertCount,
            consumptionPerZone,
            recentCriticalAlerts,
            usageByZone.Values.Sum(),
            billingTotals?.Bills ?? 0,
            billingTotals?.Outstanding ?? 0m,
            paymentTotals?.Amount ?? 0m,
            paymentTotals?.Count ?? 0,
            adminName,
            totalCustomers,
            activeMeters,
            pendingApprovalCount,
            openTicketCount,
            overdueRows.Count,
            enterpriseRate,
            lastSyncedAt,
            zonePerformance,
            overdueCustomers,
            recentActivity);
    }

    public async Task<IReadOnlyList<EnterpriseMapZoneDto>> GetEnterpriseMapAsync(
        CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var monthEnd = monthStart.AddMonths(1);

        var usageByZone = await ReadingConsumptionQuery.Create(
                dbContext,
                ReadingConsumptionQuery.UtcMidnight(monthStart),
                ReadingConsumptionQuery.UtcMidnight(monthEnd),
                (reading, previousValue) => new
                {
                    ZoneId = reading.Meter!.ZoneId,
                    ConsumptionKwh = reading.Value - previousValue!.Value
                },
                now)
            .GroupBy(row => row.ZoneId)
            .Select(group => new { ZoneId = group.Key, TotalKwh = group.Sum(row => row.ConsumptionKwh) })
            .ToDictionaryAsync(item => item.ZoneId, item => item.TotalKwh, cancellationToken);

        var zones = await dbContext.Zones.AsNoTracking()
            .OrderBy(zone => zone.Name)
            .ThenBy(zone => zone.Id)
            .Select(zone => new
            {
                zone.Id,
                zone.Name,
                zone.Latitude,
                zone.Longitude,
                CustomerCount = zone.Users.Count(user => user.Role == Role.EndUser),
                CriticalAlertCount = zone.Alerts.Count(alert =>
                    alert.Severity == AlertSeverity.Critical && alert.Status != AlertStatus.Resolved)
            })
            .ToListAsync(cancellationToken);

        var criticalAlertsByZone = await dbContext.Alerts.AsNoTracking()
            .Where(alert => alert.Severity == AlertSeverity.Critical && alert.Status != AlertStatus.Resolved)
            .OrderByDescending(alert => alert.CreatedAt)
            .Select(alert => new
            {
                alert.ZoneId,
                Alert = new MapCriticalAlertDto(alert.Id, alert.CreatedAt, alert.Meter!.MeterNumber, alert.Type, alert.Details)
            })
            .ToListAsync(cancellationToken);
        var alertDetails = criticalAlertsByZone.GroupBy(row => row.ZoneId)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<MapCriticalAlertDto>)group
                .Take(5).Select(row => row.Alert).ToArray());

        return zones
            .Select(zone => new EnterpriseMapZoneDto(
                zone.Id,
                zone.Name,
                (double?)zone.Latitude,
                (double?)zone.Longitude,
                zone.CustomerCount,
                usageByZone.GetValueOrDefault(zone.Id, 0m),
                zone.CriticalAlertCount,
                alertDetails.GetValueOrDefault(zone.Id) ?? Array.Empty<MapCriticalAlertDto>()))
            .ToList();
    }

    public async Task<DateOnly?> GetZoneDataThroughAsync(
        Guid zoneId,
        CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        var latestTimestamp = await dbContext.MeterReadings.AsNoTracking()
            .Where(reading => reading.Meter!.ZoneId == zoneId && reading.Timestamp <= now)
            .MaxAsync(reading => (DateTimeOffset?)reading.Timestamp, cancellationToken);
        return latestTimestamp.HasValue ? DateOnly.FromDateTime(latestTimestamp.Value.UtcDateTime) : null;
    }

    public async Task<IReadOnlyList<ConsumptionPointDto>?> GetConsumptionAsync(
        ConsumptionScope scope,
        Guid? id,
        ConsumptionRange range,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(scope))
            throw new InvalidPagedQueryException("scope", "scope must be user, zone, or enterprise.");
        if (!Enum.IsDefined(range))
            throw new InvalidPagedQueryException("range", "range must be day, week, month, or year.");
        if (scope is ConsumptionScope.User or ConsumptionScope.Zone && !id.HasValue)
            throw new InvalidPagedQueryException("id", "id is required for user and zone scopes.");

        if (scope == ConsumptionScope.User &&
            !await dbContext.DomainUsers.AsNoTracking().AnyAsync(user => user.Id == id!.Value, cancellationToken))
            return null;
        if (scope == ConsumptionScope.Zone &&
            !await dbContext.Zones.AsNoTracking().AnyAsync(zone => zone.Id == id!.Value, cancellationToken))
            return null;

        var now = timeProvider.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var (from, toExclusive) = GetConsumptionRange(range, today);
        var usage = ReadingConsumptionQuery.Create(
            dbContext,
            ReadingConsumptionQuery.UtcMidnight(from),
            ReadingConsumptionQuery.UtcMidnight(toExclusive),
            (reading, previousValue) => new ConsumptionUsageRow
            {
                Timestamp = reading.Timestamp,
                ConsumptionKwh = reading.Value - previousValue!.Value
            },
            now,
            userId: scope == ConsumptionScope.User ? id : null,
            zoneId: scope == ConsumptionScope.Zone ? id : null);

        if (string.Equals(dbContext.Database.ProviderName, "Microsoft.EntityFrameworkCore.Sqlite", StringComparison.Ordinal))
        {
            var rows = await usage.ToListAsync(cancellationToken);
            return BuildConsumptionSeries(range, from, today, rows);
        }

        switch (range)
        {
            case ConsumptionRange.Day:
            {
                var buckets = await usage
                    .GroupBy(row => row.Timestamp.Hour)
                    .Select(group => new { Hour = group.Key, ValueKwh = group.Sum(row => row.ConsumptionKwh) })
                    .ToDictionaryAsync(group => group.Hour, group => group.ValueKwh, cancellationToken);
                return BuildDaySeries(buckets);
            }
            case ConsumptionRange.Week:
            {
                var buckets = await usage
                    .GroupBy(row => row.Timestamp.Date)
                    .Select(group => new { Date = group.Key, ValueKwh = group.Sum(row => row.ConsumptionKwh) })
                    .ToListAsync(cancellationToken);
                return BuildWeekSeries(from, buckets.ToDictionary(
                    bucket => DateOnly.FromDateTime(bucket.Date),
                    bucket => bucket.ValueKwh));
            }
            case ConsumptionRange.Month:
            {
                var buckets = await usage
                    .GroupBy(row => ((row.Timestamp.Day - 1) / 7) + 1)
                    .Select(group => new { Week = group.Key, ValueKwh = group.Sum(row => row.ConsumptionKwh) })
                    .ToDictionaryAsync(group => group.Week, group => group.ValueKwh, cancellationToken);
                return BuildMonthSeries(today, buckets);
            }
            case ConsumptionRange.Year:
            {
                var buckets = await usage
                    .GroupBy(row => row.Timestamp.Month)
                    .Select(group => new { Month = group.Key, ValueKwh = group.Sum(row => row.ConsumptionKwh) })
                    .ToDictionaryAsync(group => group.Month, group => group.ValueKwh, cancellationToken);
                return BuildYearSeries(buckets);
            }
            default:
                throw new InvalidPagedQueryException("range", "The requested range is not supported.");
        }
    }

    private static IReadOnlyList<ConsumptionPointDto> BuildConsumptionSeries(
        ConsumptionRange range,
        DateOnly from,
        DateOnly today,
        IReadOnlyList<ConsumptionUsageRow> rows)
    {
        return range switch
        {
            ConsumptionRange.Day => BuildDaySeries(rows
                .GroupBy(row => row.Timestamp.UtcDateTime.Hour)
                .ToDictionary(group => group.Key, group => group.Sum(row => row.ConsumptionKwh))),
            ConsumptionRange.Week => BuildWeekSeries(from, rows
                .GroupBy(row => DateOnly.FromDateTime(row.Timestamp.UtcDateTime))
                .ToDictionary(group => group.Key, group => group.Sum(row => row.ConsumptionKwh))),
            ConsumptionRange.Month => BuildMonthSeries(today, rows
                .GroupBy(row => ((row.Timestamp.UtcDateTime.Day - 1) / 7) + 1)
                .ToDictionary(group => group.Key, group => group.Sum(row => row.ConsumptionKwh))),
            ConsumptionRange.Year => BuildYearSeries(rows
                .GroupBy(row => row.Timestamp.UtcDateTime.Month)
                .ToDictionary(group => group.Key, group => group.Sum(row => row.ConsumptionKwh))),
            _ => throw new InvalidPagedQueryException("range", "The requested range is not supported.")
        };
    }

    private static IReadOnlyList<ConsumptionPointDto> BuildDaySeries(IReadOnlyDictionary<int, decimal> buckets) =>
        Enumerable.Range(0, 24)
            .Select(hour => new ConsumptionPointDto(
                hour.ToString("00", CultureInfo.InvariantCulture) + ":00",
                buckets.GetValueOrDefault(hour, 0m)))
            .ToList();

    private static IReadOnlyList<ConsumptionPointDto> BuildWeekSeries(
        DateOnly from,
        IReadOnlyDictionary<DateOnly, decimal> byDate) =>
        Enumerable.Range(0, 7)
            .Select(offset => from.AddDays(offset))
            .Select(date => new ConsumptionPointDto(
                date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                byDate.GetValueOrDefault(date, 0m)))
            .ToList();

    private static IReadOnlyList<ConsumptionPointDto> BuildMonthSeries(
        DateOnly today,
        IReadOnlyDictionary<int, decimal> buckets)
    {
        var weekCount = ((DateTime.DaysInMonth(today.Year, today.Month) - 1) / 7) + 1;
        return Enumerable.Range(1, weekCount)
            .Select(week => new ConsumptionPointDto(
                "Week " + week.ToString(CultureInfo.InvariantCulture),
                buckets.GetValueOrDefault(week, 0m)))
            .ToList();
    }

    private static IReadOnlyList<ConsumptionPointDto> BuildYearSeries(IReadOnlyDictionary<int, decimal> buckets) =>
        Enumerable.Range(1, 12)
            .Select(month => new ConsumptionPointDto(
                CultureInfo.InvariantCulture.DateTimeFormat.GetAbbreviatedMonthName(month),
                buckets.GetValueOrDefault(month, 0m)))
            .ToList();

    private sealed class ConsumptionUsageRow
    {
        public DateTimeOffset Timestamp { get; init; }
        public decimal ConsumptionKwh { get; init; }
    }

    private static (DateOnly From, DateOnly ToExclusive) GetConsumptionRange(
        ConsumptionRange range,
        DateOnly today)
    {
        return range switch
        {
            ConsumptionRange.Day => (today, today.AddDays(1)),
            ConsumptionRange.Week => (today.AddDays(-6), today.AddDays(1)),
            ConsumptionRange.Month => (new DateOnly(today.Year, today.Month, 1),
                new DateOnly(today.Year, today.Month, 1).AddMonths(1)),
            ConsumptionRange.Year => (new DateOnly(today.Year, 1, 1), new DateOnly(today.Year + 1, 1, 1)),
            _ => throw new InvalidPagedQueryException("range", "The requested range is not supported.")
        };
    }
}
