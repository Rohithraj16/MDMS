using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MDMS.Tests;

public sealed class Phase4SchemaTests
{
    private static async Task<(SqliteConnection Connection, ApplicationDbContext DbContext)> CreateDbAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(connection)
            .Options;
        var dbContext = new ApplicationDbContext(options);
        await dbContext.Database.EnsureCreatedAsync();
        return (connection, dbContext);
    }

    [Fact]
    public async Task Model_RegistersPhase4Entities_AndNullableMeterDeactivationColumns()
    {
        var (connection, dbContext) = await CreateDbAsync();
        await using (connection)
        await using (dbContext)
        {
            var meterEntity = dbContext.Model.FindEntityType(typeof(Meter))!;
            var deactivatedReason = meterEntity.FindProperty(nameof(Meter.DeactivatedReason))!;
            var deactivatedAt = meterEntity.FindProperty(nameof(Meter.DeactivatedAt))!;

            Assert.True(deactivatedReason.IsNullable);
            Assert.Equal(500, deactivatedReason.GetMaxLength());
            Assert.True(deactivatedAt.IsNullable);

            var pcrEntity = dbContext.Model.FindEntityType(typeof(ProfileChangeRequest))!;
            Assert.Equal("ProfileChangeRequests", pcrEntity.GetTableName());
            Assert.All(pcrEntity.GetForeignKeys(), fk => Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior));

            var ticketEntity = dbContext.Model.FindEntityType(typeof(SupportTicket))!;
            Assert.Equal("SupportTickets", ticketEntity.GetTableName());
            Assert.All(ticketEntity.GetForeignKeys(), fk => Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior));
            Assert.Contains(
                ticketEntity.GetIndexes(),
                index => index.IsUnique && index.Properties.Any(p => p.Name == nameof(SupportTicket.TicketNumber)));

            var runEntity = dbContext.Model.FindEntityType(typeof(BillGenerationRun))!;
            Assert.Equal("BillGenerationRuns", runEntity.GetTableName());
            Assert.All(runEntity.GetForeignKeys(), fk => Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior));
        }
    }

    [Fact]
    public async Task ProfileChangeRequest_NormalizesEmailsAndPersistsRelationships()
    {
        var (connection, dbContext) = await CreateDbAsync();
        await using (connection)
        await using (dbContext)
        {
            var zone = new Zone { Name = "North", Location = "City", Pincode = "500001" };
            var requester = new User
            {
                Role = Role.EndUser,
                ZoneId = zone.Id,
                Name = "Alex Customer",
                Email = "alex@example.test",
                PasswordHash = "hash",
                Phone = "9876543210"
            };
            var reviewer = new User
            {
                Role = Role.Enterprise,
                Name = "Enterprise Admin",
                Email = "admin@example.test",
                PasswordHash = "hash",
                Phone = "9000000000"
            };

            dbContext.Zones.Add(zone);
            dbContext.DomainUsers.AddRange(requester, reviewer);
            await dbContext.SaveChangesAsync();

            var localCreatedAt = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.FromHours(5.5));
            var request = new ProfileChangeRequest
            {
                UserId = requester.Id,
                RequesterRole = Role.EndUser,
                ZoneId = zone.Id,
                CurrentName = "Alex Customer",
                CurrentEmail = "  ALEX@EXAMPLE.TEST ",
                CurrentPhone = "9876543210",
                RequestedName = "Alexander Customer",
                RequestedEmail = " ALEXANDER@EXAMPLE.TEST ",
                RequestedPhone = "9998887776",
                Reason = "Legal name update",
                ReviewedByUserId = reviewer.Id,
                ReviewerNote = "Approved after check",
                Status = ProfileChangeStatus.Approved,
                CreatedAt = localCreatedAt,
                ReviewedAt = localCreatedAt.AddMinutes(5)
            };

            dbContext.ProfileChangeRequests.Add(request);
            await dbContext.SaveChangesAsync();

            var saved = await dbContext.ProfileChangeRequests.AsNoTracking()
                .SingleAsync(item => item.Id == request.Id);
            Assert.Equal("alex@example.test", saved.CurrentEmail);
            Assert.Equal("alexander@example.test", saved.RequestedEmail);
            Assert.Equal(ProfileChangeStatus.Approved, saved.Status);
            Assert.Equal(TimeSpan.Zero, saved.CreatedAt.Offset);
        }
    }

    [Fact]
    public async Task SupportTicket_EnforcesUniqueTicketNumber_AndLinksBillAndPayment()
    {
        var (connection, dbContext) = await CreateDbAsync();
        await using (connection)
        await using (dbContext)
        {
            var zone = new Zone { Name = "South", Location = "Town", Pincode = "500002" };
            var customer = new User
            {
                Role = Role.EndUser,
                ZoneId = zone.Id,
                Name = "Sam User",
                Email = "sam@example.test",
                PasswordHash = "hash",
                Phone = "9123456789"
            };
            var meter = new Meter
            {
                MeterNumber = "MTR-P4-001",
                OwnerUserId = customer.Id,
                ZoneId = zone.Id,
                Status = MeterStatus.Inactive,
                DeactivatedReason = "Customer requested disconnection",
                DeactivatedAt = new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero),
                InstalledDate = DateTimeOffset.UtcNow.AddMonths(-2),
                TariffCategory = TariffCategory.Residential
            };
            var bill = new Bill
            {
                CustomerId = customer.Id,
                MeterId = meter.Id,
                BillingMonth = new DateOnly(2026, 11, 1),
                Amount = 250.50m,
                DueDate = new DateOnly(2026, 12, 15)
            };
            var payment = new Payment
            {
                BillId = bill.Id,
                Amount = 250.50m,
                Method = PaymentMethod.Upi,
                Status = PaymentStatus.Failed,
                TransactionId = "TXN-FAIL-001",
                CreatedAt = DateTimeOffset.UtcNow
            };

            dbContext.Zones.Add(zone);
            dbContext.DomainUsers.Add(customer);
            dbContext.Meters.Add(meter);
            dbContext.Bills.Add(bill);
            dbContext.Payments.Add(payment);
            await dbContext.SaveChangesAsync();

            dbContext.SupportTickets.Add(new SupportTicket
            {
                TicketNumber = "TKT-20261208-0001",
                UserId = customer.Id,
                ZoneId = zone.Id,
                BillId = bill.Id,
                PaymentId = payment.Id,
                Category = SupportTicketCategory.Payment,
                Subject = "Failed UPI debit query",
                Description = "Payment failed at gateway."
            });
            await dbContext.SaveChangesAsync();

            dbContext.SupportTickets.Add(new SupportTicket
            {
                TicketNumber = "TKT-20261208-0001",
                UserId = customer.Id,
                Category = SupportTicketCategory.Billing,
                Subject = "Duplicate ticket number",
                Description = "Should fail unique index."
            });

            await Assert.ThrowsAsync<DbUpdateException>(() => dbContext.SaveChangesAsync());
        }
    }

    [Fact]
    public async Task BillGenerationRun_PersistsNullableTriggerUserAndCounts()
    {
        var (connection, dbContext) = await CreateDbAsync();
        await using (connection)
        await using (dbContext)
        {
            var run = new BillGenerationRun
            {
                BillingMonth = new DateOnly(2026, 12, 1),
                EligibleCount = 12,
                GeneratedCount = 10,
                ExistingCount = 1,
                SkippedCount = 1,
                SkippedMetersJson = "[{\"meterNumber\":\"MTR-1\"}]",
                TriggeredByUserId = null,
                GeneratedAt = DateTimeOffset.UtcNow
            };

            dbContext.BillGenerationRuns.Add(run);
            await dbContext.SaveChangesAsync();

            var saved = await dbContext.BillGenerationRuns.AsNoTracking().SingleAsync(item => item.Id == run.Id);
            Assert.Equal(12, saved.EligibleCount);
            Assert.Equal(10, saved.GeneratedCount);
            Assert.Null(saved.TriggeredByUserId);
            Assert.Contains("MTR-1", saved.SkippedMetersJson);
        }
    }
}
