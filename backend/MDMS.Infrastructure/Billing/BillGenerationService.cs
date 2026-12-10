using System.Globalization;
using System.Text.Json;
using MDMS.Application.Bills;
using MDMS.Application.Notifications;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Billing;

/// <summary>Creates one tariff bill per active meter, with deterministic, idempotent month processing.</summary>
public sealed class BillGenerationService(
    ApplicationDbContext dbContext,
    TimeProvider timeProvider,
    INotificationEventPublisher notificationPublisher) : IBillGenerationService
{
    public BillGenerationService(ApplicationDbContext dbContext, TimeProvider timeProvider)
        : this(dbContext, timeProvider, new Notifications.NotificationEventPublisher(dbContext, timeProvider))
    {
    }

    public async Task<BillGenerationResult> GenerateAsync(
        DateOnly billingMonth,
        Guid? actorUserId = null,
        CancellationToken cancellationToken = default)
    {
        if (billingMonth.Day != 1)
            throw new ArgumentException("Billing month must be the first day of a month.", nameof(billingMonth));

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        if (dbContext.Database.IsNpgsql())
        {
            var lockKey = billingMonth.Year * 100 + billingMonth.Month;
            await dbContext.Database.ExecuteSqlRawAsync(
                "SELECT pg_advisory_xact_lock({0}, {1})", new object[] { 20261208, lockKey }, cancellationToken);
        }
        var monthEnd = billingMonth.AddMonths(1);
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var activeMeters = await dbContext.Meters.AsNoTracking()
            .Where(meter => meter.Status == MeterStatus.Active &&
                meter.OwnerUser!.IsActive &&
                meter.Zone!.Status == ZoneStatus.Active)
            .OrderBy(meter => meter.MeterNumber)
            .Select(meter => new { meter.Id, meter.MeterNumber, meter.OwnerUserId, meter.InstalledDate })
            .ToListAsync(cancellationToken);
        var existingMeterIds = await dbContext.Bills.AsNoTracking()
            .Where(bill => bill.BillingMonth == billingMonth && bill.MeterId.HasValue)
            .Select(bill => bill.MeterId!.Value)
            .ToHashSetAsync(cancellationToken);
        var generated = new List<Bill>();
        var skipped = new List<SkippedMeterDto>();
        var existingCount = 0;

        foreach (var meter in activeMeters)
        {
            if (existingMeterIds.Contains(meter.Id))
            {
                existingCount++;
                continue;
            }

            var beforeMonth = await dbContext.MeterReadings.AsNoTracking()
                .Where(reading => reading.MeterId == meter.Id && reading.Timestamp < UtcStart(billingMonth))
                .OrderByDescending(reading => reading.Timestamp)
                .Select(reading => (decimal?)reading.Value)
                .FirstOrDefaultAsync(cancellationToken);
            var monthReadings = await dbContext.MeterReadings.AsNoTracking()
                .Where(reading => reading.MeterId == meter.Id &&
                    reading.Timestamp >= UtcStart(billingMonth) && reading.Timestamp < UtcStart(monthEnd))
                .OrderBy(reading => reading.Timestamp)
                .Select(reading => new { reading.Value, reading.Timestamp })
                .ToListAsync(cancellationToken);

            var installedDuringMonth = meter.InstalledDate >= UtcStart(billingMonth) &&
                meter.InstalledDate < UtcStart(monthEnd);
            decimal? baseline = beforeMonth;
            if (baseline is null && installedDuringMonth && monthReadings.Count > 0)
            {
                // A newly installed meter has no pre-month history. Its first actual
                // commissioning reading is the baseline; only subsequent readings are billed.
                var baselineReading = monthReadings.FirstOrDefault(reading => reading.Timestamp >= meter.InstalledDate);
                if (baselineReading is not null)
                {
                    baseline = baselineReading.Value;
                    monthReadings = monthReadings
                        .Where(reading => reading.Timestamp > baselineReading.Timestamp)
                        .ToList();
                }
            }

            if (baseline is null)
            {
                skipped.Add(new SkippedMeterDto(meter.Id, meter.MeterNumber,
                    "No baseline reading exists before the billing month."));
                continue;
            }
            if (monthReadings.Count == 0)
            {
                skipped.Add(new SkippedMeterDto(meter.Id, meter.MeterNumber,
                    installedDuringMonth
                        ? "No post-installation reading exists after the commissioning baseline."
                        : "No readings exist during the billing month."));
                continue;
            }

            var dailyReadings = monthReadings
                .GroupBy(reading => DateOnly.FromDateTime(reading.Timestamp.UtcDateTime))
                .OrderBy(group => group.Key)
                .Select(group => new { Date = group.Key, Reading = group.Last().Value })
                .ToList();
            var days = new List<BillDay>(dailyReadings.Count);
            var previousReading = baseline.Value;
            var invalid = false;
            foreach (var dailyReading in dailyReadings)
            {
                if (dailyReading.Reading < previousReading)
                {
                    invalid = true;
                    break;
                }
                days.Add(new BillDay
                {
                    Date = dailyReading.Date,
                    Reading = dailyReading.Reading,
                    Consumption = dailyReading.Reading - previousReading
                });
                previousReading = dailyReading.Reading;
            }
            if (invalid)
            {
                skipped.Add(new SkippedMeterDto(meter.Id, meter.MeterNumber,
                    "A cumulative reading decreased during the billing month."));
                continue;
            }

            var calculation = OfficialTariff.CalculateBill(days.Sum(day => day.Consumption));
            var dueDate = OfficialTariff.GetDueDate(billingMonth);
            var lateFee = dueDate < today ? OfficialTariff.LateFee : 0m;
            var amount = calculation.Total + lateFee;
            AllocateDailyCosts(days, amount);
            generated.Add(new Bill
            {
                CustomerId = meter.OwnerUserId,
                MeterId = meter.Id,
                BillingMonth = billingMonth,
                Amount = amount,
                EnergyCharge = calculation.EnergyCharge,
                FixedCharge = calculation.FixedCharge,
                Tax = calculation.Tax,
                LateFee = lateFee,
                DueDate = dueDate,
                GeneratedAt = timeProvider.GetUtcNow(),
                Status = lateFee > 0 ? BillStatus.Overdue : BillStatus.Pending,
                Days = days
            });
        }

        var currency = await dbContext.EnterpriseSettings.AsNoTracking()
            .Where(s => s.Key == "BillingCurrency")
            .Select(s => s.Value)
            .SingleOrDefaultAsync(cancellationToken);
        var currencyCode = string.IsNullOrWhiteSpace(currency) ? "INR" : currency.Trim().ToUpperInvariant();
        var generatedAt = timeProvider.GetUtcNow();

        dbContext.Bills.AddRange(generated);
        foreach (var bill in generated)
            await notificationPublisher.PublishAsync(bill.CustomerId, NotificationType.Billing,
                $"Your {bill.BillingMonth:MMMM yyyy} bill is ready",
                $"Your {bill.BillingMonth:MMMM yyyy} bill is ready. Amount: {currencyCode} {bill.Amount.ToString("0.00", CultureInfo.InvariantCulture)}; due {bill.DueDate:yyyy-MM-dd}.",
                cancellationToken);

        dbContext.BillGenerationRuns.Add(new BillGenerationRun
        {
            BillingMonth = billingMonth,
            EligibleCount = activeMeters.Count,
            GeneratedCount = generated.Count,
            ExistingCount = existingCount,
            SkippedCount = skipped.Count,
            SkippedMetersJson = skipped.Count == 0 ? null : JsonSerializer.Serialize(skipped),
            TriggeredByUserId = actorUserId,
            GeneratedAt = generatedAt
        });

        if (actorUserId.HasValue)
        {
            dbContext.AuditLogs.Add(new AuditLog
            {
                UserId = actorUserId.Value,
                Action = "BillGeneration",
                Resource = $"Bills:{billingMonth:yyyy-MM};eligible={activeMeters.Count};generated={generated.Count};existing={existingCount};skipped={skipped.Count}",
                Status = AuditLogStatus.Success,
                Timestamp = generatedAt
            });
        }
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new BillGenerationResult(
            billingMonth,
            generated.Count,
            existingCount,
            skipped,
            activeMeters.Count,
            generatedAt);
    }

    private static DateTimeOffset UtcStart(DateOnly date) =>
        new(date.Year, date.Month, date.Day, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Allocate the final bill total by daily kWh, rounding to cents and putting the remainder on the last day.</summary>
    private static void AllocateDailyCosts(IReadOnlyList<BillDay> days, decimal total)
    {
        if (days.Count == 0)
            return;
        var units = days.Sum(day => day.Consumption);
        var assigned = 0m;
        for (var index = 0; index < days.Count; index++)
        {
            var cost = index == days.Count - 1
                ? total - assigned
                : decimal.Round(units > 0
                    ? total * days[index].Consumption / units
                    : total / days.Count, 2, MidpointRounding.AwayFromZero);
            days[index].Cost = cost;
            assigned += cost;
        }
    }
}
