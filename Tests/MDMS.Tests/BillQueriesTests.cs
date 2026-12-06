using MDMS.Application.Common;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Repositories;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MDMS.Tests;

public sealed class BillQueriesTests
{
    [Fact]
    public async Task GetPagedAsync_StatusFilterReturnsOnlyMatchingBillsForRequestedCustomer()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        await using var dbContext = new ApplicationDbContext(options);
        await dbContext.Database.EnsureCreatedAsync();

        var customer = NewCustomer();
        var otherCustomer = NewCustomer();
        dbContext.DomainUsers.AddRange(customer, otherCustomer);
        await dbContext.SaveChangesAsync();

        var pendingBill = NewBill(customer.Id, BillStatus.Pending, new DateOnly(2026, 12, 1));
        var paidBill = NewBill(customer.Id, BillStatus.Paid, new DateOnly(2026, 11, 1));
        var otherCustomerBill = NewBill(otherCustomer.Id, BillStatus.Pending, new DateOnly(2026, 10, 1));
        dbContext.Bills.AddRange(pendingBill, paidBill, otherCustomerBill);
        await dbContext.SaveChangesAsync();

        var result = await new BillQueries(dbContext).GetPagedAsync(
            customer.Id,
            new PagedQuery(),
            BillStatus.Pending);

        var bill = Assert.Single(result.Items);
        Assert.Equal(pendingBill.Id, bill.Id);
        Assert.Equal(BillStatus.Pending, bill.Status);
        Assert.Equal(1, result.TotalCount);
    }

    private static User NewCustomer() => new()
    {
        Id = Guid.NewGuid(),
        Name = "Bill Test Customer",
        Email = $"{Guid.NewGuid():N}@test.local",
        PasswordHash = "test-hash",
        Phone = "+910000000000",
        Role = Role.EndUser,
        IsActive = true
    };

    private static Bill NewBill(Guid customerId, BillStatus status, DateOnly billingMonth) => new()
    {
        Id = Guid.NewGuid(),
        CustomerId = customerId,
        BillingMonth = billingMonth,
        Amount = 123.45m,
        DueDate = billingMonth.AddDays(19),
        Status = status,
        PaidOn = status == BillStatus.Paid ? new DateTimeOffset(2026, 11, 14, 0, 0, 0, TimeSpan.Zero) : null
    };
}
