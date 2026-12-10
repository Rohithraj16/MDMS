using MDMS.Application.Payments;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Payments;
using MDMS.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MDMS.Tests;

public sealed class PaymentServiceTests
{
    [Fact]
    public async Task PayAsync_SuccessMarksBillPaidAndStoresPaymentAndAudit()
    {
        await using var db = await CreateDatabaseAsync();
        var (customer, bill) = await AddBillAsync(db);
        var gateway = new FixedGateway(true);
        var service = new PaymentService(db, gateway, TimeProvider.System);

        var result = await service.PayAsync(bill.Id, customer.Id, PaymentMethod.Upi);

        Assert.True(result.Succeeded);
        Assert.NotNull(result.Payment);
        Assert.Equal(PaymentStatus.Succeeded, result.Payment.Status);
        Assert.Equal(BillStatus.Paid, (await db.Bills.SingleAsync()).Status);
        Assert.Equal(1, await db.Payments.CountAsync(payment => payment.Status == PaymentStatus.Succeeded));
        Assert.Equal("PaymentSucceeded", (await db.AuditLogs.SingleAsync()).Action);
    }

    [Fact]
    public async Task PayAsync_FailureLeavesBillUnpaidAndAllowsRetry()
    {
        await using var db = await CreateDatabaseAsync();
        var (customer, bill) = await AddBillAsync(db);
        var gateway = new FixedGateway(false);
        var service = new PaymentService(db, gateway, TimeProvider.System);

        var result = await service.PayAsync(bill.Id, customer.Id, PaymentMethod.Card);

        Assert.False(result.Succeeded);
        Assert.NotEmpty(result.TransactionId);
        Assert.Equal(PaymentStatus.Failed, (await db.Payments.SingleAsync()).Status);
        Assert.Equal(BillStatus.Pending, (await db.Bills.SingleAsync()).Status);
        Assert.Equal("PaymentFailed", (await db.AuditLogs.SingleAsync()).Action);
    }

    [Fact]
    public async Task PayAsync_AlreadyPaidBillCannotBePaidAgain()
    {
        await using var db = await CreateDatabaseAsync();
        var (customer, bill) = await AddBillAsync(db);
        var gateway = new FixedGateway(true);
        var service = new PaymentService(db, gateway, TimeProvider.System);

        await service.PayAsync(bill.Id, customer.Id, PaymentMethod.NetBanking);
        var duplicate = await service.PayAsync(bill.Id, customer.Id, PaymentMethod.NetBanking);

        Assert.False(duplicate.Succeeded);
        Assert.Empty(duplicate.TransactionId);
        Assert.Equal(1, gateway.AttemptCount);
        Assert.Single(await db.Payments.ToListAsync());
    }

    private static async Task<ApplicationDbContext> CreateDatabaseAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        var db = new ApplicationDbContext(options);
        await db.Database.EnsureCreatedAsync();
        return db;
    }

    private static async Task<(User Customer, Bill Bill)> AddBillAsync(ApplicationDbContext db)
    {
        var customer = new User
        {
            Name = "Payment Test Customer",
            Email = $"{Guid.NewGuid():N}@test.local",
            PasswordHash = "test-hash",
            Phone = "+910000000000",
            Role = Role.EndUser
        };
        var bill = new Bill
        {
            CustomerId = customer.Id,
            BillingMonth = new DateOnly(2026, 12, 1),
            Amount = 120m,
            EnergyCharge = 66.67m,
            FixedCharge = 50m,
            Tax = 3.33m,
            DueDate = new DateOnly(2027, 1, 12),
            Status = BillStatus.Pending
        };
        db.DomainUsers.Add(customer);
        db.Bills.Add(bill);
        await db.SaveChangesAsync();
        return (customer, bill);
    }

    private sealed class FixedGateway(bool succeeds) : IPaymentGateway
    {
        public int AttemptCount { get; private set; }

        public Task<MockGatewayResult> ProcessAsync(PaymentMethod method, CancellationToken cancellationToken = default)
        {
            AttemptCount++;
            return Task.FromResult(new MockGatewayResult(succeeds, $"TEST-{Guid.NewGuid():N}"));
        }
    }
}
