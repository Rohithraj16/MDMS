using MDMS.Application.Bills;
using MDMS.Application.Notifications;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Billing;

public sealed class BillLifecycleService(
    ApplicationDbContext db,
    TimeProvider clock,
    INotificationEventPublisher notificationPublisher) : IBillLifecycleService
{
    public BillLifecycleService(ApplicationDbContext db, TimeProvider clock)
        : this(db, clock, new Notifications.NotificationEventPublisher(db, clock))
    {
    }

    public async Task<BillLifecycleResult> ProcessAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var overdueCandidates = await db.Bills.Include(bill => bill.Days)
            .Where(bill => bill.Status != BillStatus.Paid && bill.DueDate < today && bill.LateFee == 0m)
            .OrderBy(bill => bill.DueDate).Take(500).ToListAsync(cancellationToken);
        var reminderCandidates = await db.Bills
            .Where(bill => bill.Status == BillStatus.Pending && bill.DueDate == today.AddDays(3) && bill.DueReminderSentAt == null)
            .OrderBy(bill => bill.DueDate).Take(500).ToListAsync(cancellationToken);
        var overdueCount = 0;
        var reminderCount = 0;

        foreach (var bill in overdueCandidates)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await LockBillAsync(bill.Id, cancellationToken);
            await db.Entry(bill).ReloadAsync(cancellationToken);
            if (bill.Status != BillStatus.Paid && bill.DueDate < today && bill.LateFee == 0m)
            {
                bill.LateFee = OfficialTariff.LateFee;
                bill.Amount = decimal.Round(bill.Amount + bill.LateFee, 2, MidpointRounding.AwayFromZero);
                bill.Status = BillStatus.Overdue;
                var lastDay = await db.BillDays.Where(day => day.BillId == bill.Id)
                    .OrderByDescending(day => day.Date).FirstOrDefaultAsync(cancellationToken);
                if (lastDay is not null)
                    lastDay.Cost = decimal.Round(lastDay.Cost + bill.LateFee, 2, MidpointRounding.AwayFromZero);
                await notificationPublisher.PublishAsync(bill.CustomerId, NotificationType.Billing,
                    "Your electricity bill is overdue",
                    $"Your bill for {bill.BillingMonth:MMMM yyyy} is overdue. A late fee of INR {bill.LateFee:0.00} has been added. New amount: INR {bill.Amount:0.00}.",
                    cancellationToken);
                overdueCount++;
            }
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        foreach (var bill in reminderCandidates)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await LockBillAsync(bill.Id, cancellationToken);
            await db.Entry(bill).ReloadAsync(cancellationToken);
            if (bill.Status == BillStatus.Pending && bill.DueDate == today.AddDays(3) && bill.DueReminderSentAt is null)
            {
                bill.DueReminderSentAt = now;
                await notificationPublisher.PublishAsync(bill.CustomerId, NotificationType.Billing,
                    "Your electricity bill is due soon",
                    $"Your bill for {bill.BillingMonth:MMMM yyyy} is due on {bill.DueDate:yyyy-MM-dd}. Amount due: INR {bill.Amount:0.00}.",
                    cancellationToken);
                reminderCount++;
            }
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        return new BillLifecycleResult(overdueCount, reminderCount);
    }

    private async Task LockBillAsync(Guid billId, CancellationToken cancellationToken)
    {
        if (!db.Database.IsNpgsql()) return;
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock({0}, {1})",
            new object[] { 1296323406, BitConverter.ToInt32(billId.ToByteArray(), 0) }, cancellationToken);
    }
}
