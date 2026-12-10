using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Billing;
using MDMS.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MDMS.Tests;

public sealed class BillLifecycleServiceTests
{
    [Fact]
    public async Task ProcessAsync_AddsLateFeeOnceAndKeepsDailyCostsReconciled()
    {
        await using var db = await CreateDbAsync();
        var (customer, bill) = await AddCustomerAndBillAsync(db, dueDate: new DateOnly(2026, 12, 7));
        var day = new BillDay { BillId = bill.Id, Date = new DateOnly(2026, 12, 1), Reading = 10, Consumption = 10, Cost = 100 };
        db.BillDays.Add(day);
        await db.SaveChangesAsync();
        var service = new BillLifecycleService(db,
            new FixedTimeProvider(new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero)));

        var first = await service.ProcessAsync();
        var second = await service.ProcessAsync();

        Assert.Equal(1, first.OverdueCount);
        Assert.Equal(0, second.OverdueCount);
        Assert.Equal(BillStatus.Overdue, bill.Status);
        Assert.Equal(25m, bill.LateFee);
        Assert.Equal(125m, bill.Amount);
        Assert.Equal(125m, day.Cost);
        Assert.Equal(125m, await db.BillDays.SumAsync(item => item.Cost));
        Assert.Single(await db.Notifications.Where(item => item.UserId == customer.Id).ToListAsync());
    }

    [Fact]
    public async Task ProcessAsync_QueuesDueReminderOnceThreeDaysBeforeDueDate()
    {
        await using var db = await CreateDbAsync();
        var (customer, bill) = await AddCustomerAndBillAsync(db, dueDate: new DateOnly(2026, 12, 11));
        var service = new BillLifecycleService(db,
            new FixedTimeProvider(new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero)));

        var first = await service.ProcessAsync();
        var second = await service.ProcessAsync();

        Assert.Equal(1, first.DueReminderCount);
        Assert.Equal(0, second.DueReminderCount);
        Assert.NotNull(bill.DueReminderSentAt);
        Assert.Single(await db.Notifications.Where(item => item.UserId == customer.Id).ToListAsync());
    }

    private static async Task<ApplicationDbContext> CreateDbAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        var db = new ApplicationDbContext(options);
        await db.Database.EnsureCreatedAsync();
        return db;
    }

    private static async Task<(User Customer, Bill Bill)> AddCustomerAndBillAsync(ApplicationDbContext db, DateOnly dueDate)
    {
        var customer = new User
        {
            Name = "Lifecycle Customer",
            Email = $"{Guid.NewGuid():N}@test.local",
            PasswordHash = "test-hash",
            Phone = "+910000000000",
            Role = Role.EndUser
        };
        var bill = new Bill
        {
            CustomerId = customer.Id,
            BillingMonth = new DateOnly(2026, 11, 1),
            Amount = 100,
            EnergyCharge = 45,
            FixedCharge = 50,
            Tax = 5,
            DueDate = dueDate,
            Status = BillStatus.Pending
        };
        db.DomainUsers.Add(customer);
        db.Bills.Add(bill);
        await db.SaveChangesAsync();
        return (customer, bill);
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
