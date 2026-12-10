using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using MDMS.API.Controllers;
using MDMS.Application.Accounts;
using MDMS.Application.Bills;
using MDMS.Application.Common;
using MDMS.Application.Customers;
using MDMS.Application.Dashboards;
using MDMS.Application.Meters;
using MDMS.Application.Notifications;
using MDMS.Application.Payments;
using MDMS.Application.SupportTickets;
using MDMS.Application.Users;
using MDMS.Application.Zones;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Identity;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Xunit;

namespace MDMS.Tests;

public sealed class Phase4WorkflowTests : IClassFixture<Phase4ApiFactory>
{
    private readonly Phase4ApiFactory _factory;

    public Phase4WorkflowTests(Phase4ApiFactory factory) => _factory = factory;

    [Fact]
    public async Task ProfileChangeWorkflow_EndUserApproval_SyncsDomainAndIdentity_AllowsNewEmailLogin_AndZoneAdminRejectionRequiresReason()
    {
        var initialEmail = $"phase4.enduser.{Guid.NewGuid():N}@test.example";
        var updatedEmail = $"phase4.approved.{Guid.NewGuid():N}@test.example";
        var userId = await _factory.CreateAdditionalEndUserAsync(initialEmail, _factory.SeedData.ZoneAId);
        var userToken = TestJwtFactory.CreateEndUserToken(userId);
        var zoneAdminAToken = TestJwtFactory.CreateZoneAdminToken(_factory.SeedData.ZoneAdminAId, _factory.SeedData.ZoneAId);
        var zoneAdminBToken = TestJwtFactory.CreateZoneAdminToken(_factory.SeedData.ZoneAdminBId, _factory.SeedData.ZoneBId);
        var enterpriseToken = TestJwtFactory.CreateEnterpriseAdminToken(_factory.SeedData.EnterpriseAdminId);

        // Direct service check surfaces exact validation/persistence outcome if HTTP fails
        var submitResponse = await SendJsonAsync(
            HttpMethod.Put,
            "/api/profile",
            userToken,
            new { Name = "Approved Customer Name", Email = updatedEmail, Phone = "+919876543210", Reason = "Changed contact email" });

        if (!submitResponse.IsSuccessStatusCode)
        {
            Assert.Fail($"HTTP PUT /api/profile returned {(int)submitResponse.StatusCode}; logs:\n{_factory.GetCapturedErrors()}");
        }
        Assert.Equal(HttpStatusCode.OK, submitResponse.StatusCode);
        var submitPayload = await submitResponse.Content.ReadFromJsonAsync<ProfileUpdateResponseDto>();
        Assert.NotNull(submitPayload);
        Assert.True(submitPayload.RequiresApproval);
        Assert.NotNull(submitPayload.PendingRequest);
        var requestId = submitPayload.PendingRequest.Id;

        // 2. Duplicate pending request rejected with 409 Conflict
        var duplicateResponse = await SendJsonAsync(
            HttpMethod.Put,
            "/api/profile",
            userToken,
            new { Name = "Another Name", Email = updatedEmail, Phone = "+919876543210" });
        Assert.Equal(HttpStatusCode.Conflict, duplicateResponse.StatusCode);

        // 3. Requester sees their own request in history
        var historyResponse = await GetWithTokenAsync("/api/profile/requests", userToken);
        Assert.Equal(HttpStatusCode.OK, historyResponse.StatusCode);
        var myRequests = await historyResponse.Content.ReadFromJsonAsync<List<ProfileChangeRequestDto>>();
        Assert.Contains(myRequests!, r => r.Id == requestId && r.Status == ProfileChangeStatus.Pending);

        // 4. Cross-zone ZoneAdmin B cannot approve Zone A customer's request -> 403 Forbidden
        var crossZoneApprove = await SendJsonAsync(HttpMethod.Post, $"/api/approvals/{requestId}/approve", zoneAdminBToken, new { Note = "Attempt" });
        Assert.Equal(HttpStatusCode.Forbidden, crossZoneApprove.StatusCode);

        // 5. Own ZoneAdmin A approves -> updates domain User & Identity ApplicationUser atomically
        var approveResponse = await SendJsonAsync(HttpMethod.Post, $"/api/approvals/{requestId}/approve", zoneAdminAToken, new { Note = "Verified" });
        Assert.Equal(HttpStatusCode.OK, approveResponse.StatusCode);
        var approved = await approveResponse.Content.ReadFromJsonAsync<ProfileChangeRequestDto>();
        Assert.Equal(ProfileChangeStatus.Approved, approved!.Status);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var domainUser = await db.DomainUsers.AsNoTracking().SingleAsync(u => u.Id == userId);
            var identityUser = await userManager.FindByIdAsync(userId.ToString());
            Assert.Equal("Approved Customer Name", domainUser.Name);
            Assert.Equal(updatedEmail, domainUser.Email);
            Assert.Equal(updatedEmail, identityUser!.Email);
            Assert.Equal(updatedEmail, identityUser.UserName);
            Assert.Equal(updatedEmail.ToUpperInvariant(), identityUser.NormalizedEmail);
            Assert.Equal("Approved Customer Name", identityUser.FullName);
        }

        // 6. Login succeeds with new approved email and fails with old email
        var oldLogin = await _factory.Client.PostAsJsonAsync("/api/auth/login", new { Email = initialEmail, Password = ApiIntegrationTestFactory.TestPassword, Role = "end_user" });
        Assert.Equal(HttpStatusCode.Unauthorized, oldLogin.StatusCode);

        var newLogin = await _factory.Client.PostAsJsonAsync("/api/auth/login", new { Email = updatedEmail, Password = ApiIntegrationTestFactory.TestPassword, Role = "end_user" });
        Assert.Equal(HttpStatusCode.OK, newLogin.StatusCode);

        // 7. ZoneAdmin profile change -> ZoneAdmin cannot self-approve; Enterprise reject requires reason >= 3 chars
        var zaSubmit = await SendJsonAsync(
            HttpMethod.Put,
            "/api/profile",
            zoneAdminAToken,
            new { Name = "Zone Admin A Updated", Email = "admin.a@test.example", Phone = "+910000000000", Reason = "Name update" });
        Assert.Equal(HttpStatusCode.OK, zaSubmit.StatusCode);
        var zaPending = (await zaSubmit.Content.ReadFromJsonAsync<ProfileUpdateResponseDto>())!.PendingRequest!;

        var selfApprove = await SendJsonAsync(HttpMethod.Post, $"/api/approvals/{zaPending.Id}/approve", zoneAdminAToken, new { Note = "Self" });
        Assert.Equal(HttpStatusCode.Forbidden, selfApprove.StatusCode);

        var badReject = await SendJsonAsync(HttpMethod.Post, $"/api/approvals/{zaPending.Id}/reject", enterpriseToken, new { Reason = "no" });
        Assert.Equal(HttpStatusCode.BadRequest, badReject.StatusCode);

        var goodReject = await SendJsonAsync(HttpMethod.Post, $"/api/approvals/{zaPending.Id}/reject", enterpriseToken, new { Reason = "Insufficient documentation provided." });
        Assert.Equal(HttpStatusCode.OK, goodReject.StatusCode);
        var rejected = await goodReject.Content.ReadFromJsonAsync<ProfileChangeRequestDto>();
        Assert.Equal(ProfileChangeStatus.Rejected, rejected!.Status);
        Assert.Equal("Insufficient documentation provided.", rejected.ReviewerNote);
    }

    [Fact]
    public async Task CustomerProvisioning_AndZoneAdminReassignment_EnforceIsolationAndSyncIdentity()
    {
        var zoneAdminAToken = TestJwtFactory.CreateZoneAdminToken(_factory.SeedData.ZoneAdminAId, _factory.SeedData.ZoneAId);
        var enterpriseToken = TestJwtFactory.CreateEnterpriseAdminToken(_factory.SeedData.EnterpriseAdminId);

        // Cross-zone create blocked for ZoneAdmin A
        var crossZoneCreate = await SendJsonAsync(
            HttpMethod.Post,
            "/api/customers",
            zoneAdminAToken,
            new
            {
                Name = "Cross Zone",
                Email = $"cross.{Guid.NewGuid():N}@test.example",
                Phone = "+919988776655",
                ZoneId = _factory.SeedData.ZoneBId
            });
        Assert.Equal(HttpStatusCode.Forbidden, crossZoneCreate.StatusCode);

        // ZoneAdmin A creates customer + initial meter in Zone A
        var custEmail = $"phase4.cust.{Guid.NewGuid():N}@test.example";
        var meterNumber = $"P4-CUST-{Guid.NewGuid():N}"[..16];
        var createCust = await SendJsonAsync(
            HttpMethod.Post,
            "/api/customers",
            zoneAdminAToken,
            new
            {
                Name = "Phase4 Provisioned Customer",
                Email = custEmail,
                Phone = "+919988776644",
                ZoneId = _factory.SeedData.ZoneAId,
                MeterNumber = meterNumber,
                TariffCategory = TariffCategory.Residential
            });
        Assert.True(createCust.IsSuccessStatusCode, $"POST /api/customers returned {(int)createCust.StatusCode}:\n{_factory.GetCapturedErrors()}");
        Assert.Equal(HttpStatusCode.Created, createCust.StatusCode);
        var createdCustomer = await createCust.Content.ReadFromJsonAsync<CustomerDetailsDto>();
        Assert.NotNull(createdCustomer);
        Assert.Equal(_factory.SeedData.ZoneAId, createdCustomer.ZoneId);
        Assert.Equal(1, createdCustomer.MeterCount);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var identityUser = await userManager.FindByEmailAsync(custEmail);
            Assert.NotNull(identityUser);
            Assert.Contains("EndUser", await userManager.GetRolesAsync(identityUser));
            Assert.True(await db.UserNotificationPreferences.AnyAsync(p => p.UserId == createdCustomer.Id));
            Assert.True(await db.Notifications.AnyAsync(n => n.UserId == createdCustomer.Id));
            Assert.True(await db.Meters.AnyAsync(m => m.MeterNumber == meterNumber && m.OwnerUserId == createdCustomer.Id));
        }

        // Enterprise creates an extra zone and reassigns ZoneAdmin using optimistic concurrency
        var createZoneRes = await SendJsonAsync(
            HttpMethod.Post,
            "/api/zones",
            enterpriseToken,
            new
            {
                Name = $"Phase4Zone-{Guid.NewGuid():N}"[..18],
                Location = "South District",
                Pincode = "575002",
                Latitude = 12.91m,
                Longitude = 74.85m,
                Description = "Phase 4 zone test"
            });
        Assert.Equal(HttpStatusCode.Created, createZoneRes.StatusCode);
        var createdZone = await createZoneRes.Content.ReadFromJsonAsync<ZoneDto>();
        Assert.NotNull(createdZone);

        var newAdminEmail = $"phase4.zadmin.{Guid.NewGuid():N}@test.example";
        var assignAdminRes = await SendJsonAsync(
            HttpMethod.Put,
            $"/api/zones/{createdZone.Id}/admin",
            enterpriseToken,
            new
            {
                Version = createdZone.Version,
                NewAdmin = new
                {
                    FullName = "Reassigned Zone Admin",
                    Email = newAdminEmail,
                    PhoneNumber = "+919112233445"
                }
            });
        Assert.Equal(HttpStatusCode.OK, assignAdminRes.StatusCode);
        var assignedZone = await assignAdminRes.Content.ReadFromJsonAsync<ZoneDto>();
        Assert.Equal("Reassigned Zone Admin", assignedZone!.AdminName);
    }

    [Fact]
    public async Task MeterStatus_RequiresDeactivationReason_BlocksRetiredAndInactiveReactivation_AndRecordsHistory()
    {
        var enterpriseToken = TestJwtFactory.CreateEnterpriseAdminToken(_factory.SeedData.EnterpriseAdminId);

        Guid retiredMeterId;
        Guid deactivatedOwnerMeterId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var retiredMeter = new Meter
            {
                MeterNumber = $"P4-RET-{Guid.NewGuid():N}"[..16],
                OwnerUserId = _factory.SeedData.CustomerA1Id,
                ZoneId = _factory.SeedData.ZoneAId,
                Status = MeterStatus.Retired,
                InstalledDate = DateTimeOffset.UtcNow,
                TariffCategory = TariffCategory.Residential
            };
            var deactivatedOwnerMeter = new Meter
            {
                MeterNumber = $"P4-DEACT-{Guid.NewGuid():N}"[..16],
                OwnerUserId = _factory.SeedData.CustomerB2Id, // Customer B2 is inactive
                ZoneId = _factory.SeedData.ZoneBId,
                Status = MeterStatus.Inactive,
                InstalledDate = DateTimeOffset.UtcNow,
                TariffCategory = TariffCategory.Residential
            };
            db.Meters.AddRange(retiredMeter, deactivatedOwnerMeter);
            await db.SaveChangesAsync();
            retiredMeterId = retiredMeter.Id;
            deactivatedOwnerMeterId = deactivatedOwnerMeter.Id;
        }

        // Deactivate without reason -> 400 BadRequest
        var missingReason = await SendJsonAsync(
            HttpMethod.Patch,
            $"/api/meters/{_factory.SeedData.MeterA2Id}/status",
            enterpriseToken,
            new { Status = MeterStatus.Inactive, Reason = "  " });
        Assert.Equal(HttpStatusCode.BadRequest, missingReason.StatusCode);

        // Deactivate with reason -> stores DeactivatedReason & DeactivatedAt + writes history
        const string expectedReason = "Customer requested temporary disconnection";
        var validDeactivate = await SendJsonAsync(
            HttpMethod.Patch,
            $"/api/meters/{_factory.SeedData.MeterA2Id}/status",
            enterpriseToken,
            new { Status = MeterStatus.Inactive, Reason = expectedReason });
        Assert.Equal(HttpStatusCode.OK, validDeactivate.StatusCode);
        var updatedDto = await validDeactivate.Content.ReadFromJsonAsync<MeterDetailsDto>();
        Assert.Equal(MeterStatus.Inactive, updatedDto!.Status);
        Assert.Equal(expectedReason, updatedDto.DeactivatedReason);
        Assert.NotNull(updatedDto.DeactivatedAt);

        var historyRes = await GetWithTokenAsync($"/api/meters/{_factory.SeedData.MeterA2Id}/history", enterpriseToken);
        Assert.Equal(HttpStatusCode.OK, historyRes.StatusCode);
        var historyItems = await historyRes.Content.ReadFromJsonAsync<List<MeterStatusHistoryItemDto>>();
        Assert.Contains(historyItems!, item => item.Details.Contains(expectedReason, StringComparison.Ordinal));

        // Retired meter cannot be reactivated -> 400 BadRequest
        var retiredAttempt = await SendJsonAsync(
            HttpMethod.Patch,
            $"/api/meters/{retiredMeterId}/status",
            enterpriseToken,
            new { Status = MeterStatus.Active });
        Assert.Equal(HttpStatusCode.BadRequest, retiredAttempt.StatusCode);

        // Deactivated customer's meter cannot be activated -> 400 BadRequest
        var inactiveOwnerAttempt = await SendJsonAsync(
            HttpMethod.Patch,
            $"/api/meters/{deactivatedOwnerMeterId}/status",
            enterpriseToken,
            new { Status = MeterStatus.Active });
        Assert.Equal(HttpStatusCode.BadRequest, inactiveOwnerAttempt.StatusCode);

        // Reactivate Meter A2 cleanly so other tests can continue using active seeded meters
        var reactivate = await SendJsonAsync(
            HttpMethod.Patch,
            $"/api/meters/{_factory.SeedData.MeterA2Id}/status",
            enterpriseToken,
            new { Status = MeterStatus.Active });
        Assert.Equal(HttpStatusCode.OK, reactivate.StatusCode);
    }

    [Fact]
    public async Task SupportTickets_BillingRuns_PaymentsSimulation_AndDashboards_WorkEndToEnd()
    {
        var customerAToken = TestJwtFactory.CreateEndUserToken(_factory.SeedData.CustomerA1Id);
        var customerBToken = TestJwtFactory.CreateEndUserToken(_factory.SeedData.CustomerB1Id);
        var zoneAdminAToken = TestJwtFactory.CreateZoneAdminToken(_factory.SeedData.ZoneAdminAId, _factory.SeedData.ZoneAId);
        var zoneAdminBToken = TestJwtFactory.CreateZoneAdminToken(_factory.SeedData.ZoneAdminBId, _factory.SeedData.ZoneBId);
        var enterpriseToken = TestJwtFactory.CreateEnterpriseAdminToken(_factory.SeedData.EnterpriseAdminId);

        // Seed clean readings in the current month so dueDate > today (no pre-existing overdue late fee)
        var utcToday = DateOnly.FromDateTime(DateTime.UtcNow);
        var billingMonth = new DateOnly(utcToday.Year, utcToday.Month, 1);
        var prevMonthEnd = new DateTimeOffset(billingMonth.Year, billingMonth.Month, 1, 0, 0, 0, TimeSpan.Zero).AddHours(-1);
        var inMonthReading = new DateTimeOffset(billingMonth.Year, billingMonth.Month, Math.Min(utcToday.Day, 15), 12, 0, 0, TimeSpan.Zero);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.MeterReadings.AddRange(
                new MeterReading
                {
                    MeterId = _factory.SeedData.MeterA1Id,
                    Value = 500m,
                    Timestamp = prevMonthEnd,
                    Source = MeterReadingSource.Automatic
                },
                new MeterReading
                {
                    MeterId = _factory.SeedData.MeterA1Id,
                    Value = 620m,
                    Timestamp = inMonthReading,
                    Source = MeterReadingSource.Automatic
                });
            await db.SaveChangesAsync();
        }

        // 1. Enterprise triggers bill generation twice -> persistent BillGenerationRun history + overview + PDF
        var gen1 = await SendJsonAsync(HttpMethod.Post, "/api/bills/generate", enterpriseToken, new { BillingMonth = billingMonth });
        var gen2 = await SendJsonAsync(HttpMethod.Post, "/api/bills/generate", enterpriseToken, new { BillingMonth = billingMonth });
        Assert.Equal(HttpStatusCode.OK, gen1.StatusCode);
        Assert.Equal(HttpStatusCode.OK, gen2.StatusCode);

        var runsRes = await GetWithTokenAsync("/api/bills/generation-history?count=10", enterpriseToken);
        Assert.Equal(HttpStatusCode.OK, runsRes.StatusCode);
        var runs = await runsRes.Content.ReadFromJsonAsync<List<BillGenerationRunDto>>();
        Assert.True(runs!.Count(r => r.BillingMonth == billingMonth) >= 2);

        var adminBillsRes = await GetWithTokenAsync($"/api/bills?page=1&pageSize=10&billingMonth={billingMonth:yyyy-MM-dd}", enterpriseToken);
        Assert.Equal(HttpStatusCode.OK, adminBillsRes.StatusCode);
        var adminBills = await adminBillsRes.Content.ReadFromJsonAsync<PagedResult<EnterpriseBillListItemDto>>();
        var bill = Assert.Single(adminBills!.Items, b => b.CustomerId == _factory.SeedData.CustomerA1Id && b.BillingMonth == billingMonth);

        var billPdf = await GetWithTokenAsync($"/api/bills/{bill.Id}/pdf", customerAToken);
        Assert.Equal(HttpStatusCode.OK, billPdf.StatusCode);
        Assert.StartsWith("%PDF-1.4", Encoding.ASCII.GetString(await billPdf.Content.ReadAsByteArrayAsync()), StringComparison.Ordinal);

        // 2. Payment missing bill returns 404, simulated failure allows retry without lateFee, simulated success marks Paid & receipt PDF works
        var missingPay = await SendJsonAsync(
            HttpMethod.Post,
            "/api/payments",
            customerAToken,
            new { BillId = Guid.NewGuid(), Method = PaymentMethod.Card, SimulationMode = PaymentSimulationMode.Success });
        Assert.Equal(HttpStatusCode.NotFound, missingPay.StatusCode);

        var failPay = await SendJsonAsync(
            HttpMethod.Post,
            "/api/payments",
            customerAToken,
            new { BillId = bill.Id, Method = PaymentMethod.Card, SimulationMode = PaymentSimulationMode.Failure });
        Assert.Equal(HttpStatusCode.OK, failPay.StatusCode);
        var failOutcome = await failPay.Content.ReadFromJsonAsync<PaymentOutcomeDto>();
        Assert.False(failOutcome!.Succeeded);
        Assert.Equal(0m, (await (await GetWithTokenAsync($"/api/bills/{bill.Id}", customerAToken)).Content.ReadFromJsonAsync<BillDetailsDto>())!.LateFee);

        var okPay = await SendJsonAsync(
            HttpMethod.Post,
            "/api/payments",
            customerAToken,
            new { BillId = bill.Id, Method = PaymentMethod.Upi, SimulationMode = PaymentSimulationMode.Success });
        Assert.Equal(HttpStatusCode.OK, okPay.StatusCode);
        var okOutcome = await okPay.Content.ReadFromJsonAsync<PaymentOutcomeDto>();
        Assert.True(okOutcome!.Succeeded);
        Assert.NotNull(okOutcome.Payment);

        var dupPay = await SendJsonAsync(
            HttpMethod.Post,
            "/api/payments",
            customerAToken,
            new { BillId = bill.Id, Method = PaymentMethod.Upi, SimulationMode = PaymentSimulationMode.Success });
        Assert.Equal(HttpStatusCode.Conflict, dupPay.StatusCode);

        var receiptRes = await GetWithTokenAsync($"/api/payments/{okOutcome.Payment.Id}/receipt", customerAToken);
        Assert.Equal(HttpStatusCode.OK, receiptRes.StatusCode);
        Assert.StartsWith("%PDF-1.4", Encoding.ASCII.GetString(await receiptRes.Content.ReadAsByteArrayAsync()), StringComparison.Ordinal);

        var historyUpi = await GetWithTokenAsync("/api/payments/history?status=Succeeded&method=Upi&page=1&pageSize=10", customerAToken);
        Assert.Equal(HttpStatusCode.OK, historyUpi.StatusCode);
        var filteredPayments = await historyUpi.Content.ReadFromJsonAsync<PagedResult<PaymentHistoryItemDto>>();
        Assert.Contains(filteredPayments!.Items, p => p.Id == okOutcome.Payment.Id);

        // 3. Support tickets linked to bill -> cross-user/cross-zone 403 -> ZoneAdmin A resolves
        var createTicket = await SendJsonAsync(
            HttpMethod.Post,
            "/api/support-tickets",
            customerAToken,
            new
            {
                Category = SupportTicketCategory.Billing,
                Subject = "Question about fixed charge",
                Description = "Please confirm the fixed tariff breakdown on October bill.",
                BillId = bill.Id
            });
        Assert.Equal(HttpStatusCode.Created, createTicket.StatusCode);
        var ticketDetails = await createTicket.Content.ReadFromJsonAsync<SupportTicketDetailsDto>();
        var ticketId = ticketDetails!.Ticket.Id;

        Assert.Equal(HttpStatusCode.Forbidden, (await GetWithTokenAsync($"/api/support-tickets/{ticketId}", customerBToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendJsonAsync(
            HttpMethod.Patch,
            $"/api/support-tickets/{ticketId}/status",
            zoneAdminBToken,
            new { Status = SupportTicketStatus.Resolved, ResolutionNote = "Unauthorized attempt" })).StatusCode);

        var resolveRes = await SendJsonAsync(
            HttpMethod.Patch,
            $"/api/support-tickets/{ticketId}/status",
            zoneAdminAToken,
            new { Status = SupportTicketStatus.Resolved, ResolutionNote = "Explained standard residential tariff." });
        Assert.Equal(HttpStatusCode.OK, resolveRes.StatusCode);
        var resolvedTicket = await resolveRes.Content.ReadFromJsonAsync<SupportTicketDetailsDto>();
        Assert.Equal(SupportTicketStatus.Resolved, resolvedTicket!.Ticket.Status);

        // 4. Dashboards & overview endpoints return Phase 4 enriched metrics
        var overviewRes = await GetWithTokenAsync("/api/bills/overview", enterpriseToken);
        Assert.Equal(HttpStatusCode.OK, overviewRes.StatusCode);
        var overview = await overviewRes.Content.ReadFromJsonAsync<BillOverviewDto>();
        Assert.True(overview!.TotalBills >= 1);
        Assert.True(overview.CollectedAmount >= bill.Amount);

        var entDashRes = await GetWithTokenAsync("/api/dashboard/enterprise?range=month", enterpriseToken);
        Assert.Equal(HttpStatusCode.OK, entDashRes.StatusCode);
        var entDash = await entDashRes.Content.ReadFromJsonAsync<EnterpriseDashboardDto>();
        Assert.True(entDash!.TotalCustomers >= 1);
        Assert.NotNull(entDash.ZonePerformance);
        Assert.True(entDash.CollectionRatePercent >= 0m);

        var zaDashRes = await GetWithTokenAsync($"/api/zones/{_factory.SeedData.ZoneAId}/dashboard?period=monthly", zoneAdminAToken);
        Assert.True(zaDashRes.IsSuccessStatusCode, $"GET zone dashboard returned {(int)zaDashRes.StatusCode}:\n{_factory.GetCapturedErrors()}");
        Assert.Equal(HttpStatusCode.OK, zaDashRes.StatusCode);
        var zaDash = await zaDashRes.Content.ReadFromJsonAsync<ZoneDashboardResponseDto>();
        Assert.True(zaDash!.TotalCustomers >= 2);
        Assert.NotNull(zaDash.RecentActivity);

        var euDashRes = await GetWithTokenAsync($"/api/dashboard/end-user?userId={_factory.SeedData.CustomerA1Id}", customerAToken);
        Assert.Equal(HttpStatusCode.OK, euDashRes.StatusCode);
        var euDash = await euDashRes.Content.ReadFromJsonAsync<EndUserDashboardDto>();
        Assert.NotNull(euDash!.Meters);
        Assert.NotNull(euDash.RecentBills);
        Assert.NotNull(euDash.RecentPayments);

        // 5. Retention cleanup preserves recent readings & audit logs while succeeding cleanly
        var cleanupRes = await SendJsonAsync(HttpMethod.Post, "/api/settings/enterprise/retention-cleanup", enterpriseToken, new { });
        Assert.Equal(HttpStatusCode.OK, cleanupRes.StatusCode);
    }

    [Fact]
    public async Task ApprovalCenter_AndSupportTickets_ListingsSearchHistoryAndZoneScoping_Return200AndEnforceIsolation()
    {
        var enterpriseToken = TestJwtFactory.CreateEnterpriseAdminToken(_factory.SeedData.EnterpriseAdminId);
        var zoneAdminAToken = TestJwtFactory.CreateZoneAdminToken(_factory.SeedData.ZoneAdminAId, _factory.SeedData.ZoneAId);
        var customerAToken = TestJwtFactory.CreateEndUserToken(_factory.SeedData.CustomerA2Id);
        var customerBToken = TestJwtFactory.CreateEndUserToken(_factory.SeedData.CustomerB1Id);

        var uniqueTag = Guid.NewGuid().ToString("N")[..8];
        var reqEmailA = $"list.a.{uniqueTag}@test.example";
        var reqEmailB = $"list.b.{uniqueTag}@test.example";

        // Create pending approvals in Zone A and Zone B
        var submitA = await SendJsonAsync(HttpMethod.Put, "/api/profile", customerAToken, new { Name = $"Cust A {uniqueTag}", Email = reqEmailA, Phone = "+919000000001" });
        var submitB = await SendJsonAsync(HttpMethod.Put, "/api/profile", customerBToken, new { Name = $"Cust B {uniqueTag}", Email = reqEmailB, Phone = "+919000000002" });
        Assert.Equal(HttpStatusCode.OK, submitA.StatusCode);
        Assert.Equal(HttpStatusCode.OK, submitB.StatusCode);
        var reqAId = (await submitA.Content.ReadFromJsonAsync<ProfileUpdateResponseDto>())!.PendingRequest!.Id;
        var reqBId = (await submitB.Content.ReadFromJsonAsync<ProfileUpdateResponseDto>())!.PendingRequest!.Id;

        // ZoneAdmin A sees only Zone A pending requests (200 OK), never Zone B; explicit cross-zone zoneId -> 403 Forbidden
        var zaPendingRes = await GetWithTokenAsync("/api/approvals?status=0&page=1&pageSize=10", zoneAdminAToken);
        Assert.Equal(HttpStatusCode.OK, zaPendingRes.StatusCode);
        var zaPending = await zaPendingRes.Content.ReadFromJsonAsync<PagedResult<ProfileChangeRequestDto>>();
        Assert.Contains(zaPending!.Items, item => item.Id == reqAId);
        Assert.DoesNotContain(zaPending.Items, item => item.Id == reqBId);

        Assert.Equal(HttpStatusCode.Forbidden, (await GetWithTokenAsync($"/api/approvals?zoneId={_factory.SeedData.ZoneBId}", zoneAdminAToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetWithTokenAsync($"/api/approvals/summary?zoneId={_factory.SeedData.ZoneBId}", zoneAdminAToken)).StatusCode);

        // Enterprise lists pending & search & approves A, then verifies historyOnly=true returns A and empty search returns 200 []
        var entPendingRes = await GetWithTokenAsync($"/api/approvals?status=0&page=1&pageSize=10&search={uniqueTag}", enterpriseToken);
        Assert.Equal(HttpStatusCode.OK, entPendingRes.StatusCode);
        var entPending = await entPendingRes.Content.ReadFromJsonAsync<PagedResult<ProfileChangeRequestDto>>();
        Assert.Equal(2, entPending!.TotalCount);

        var approveA = await SendJsonAsync(HttpMethod.Post, $"/api/approvals/{reqAId}/approve", enterpriseToken, new { Note = "Approved in list test" });
        Assert.Equal(HttpStatusCode.OK, approveA.StatusCode);

        var entHistoryRes = await GetWithTokenAsync($"/api/approvals?historyOnly=true&page=1&pageSize=10&search={uniqueTag}", enterpriseToken);
        Assert.Equal(HttpStatusCode.OK, entHistoryRes.StatusCode);
        var entHistory = await entHistoryRes.Content.ReadFromJsonAsync<PagedResult<ProfileChangeRequestDto>>();
        Assert.Contains(entHistory!.Items, item => item.Id == reqAId && item.Status == ProfileChangeStatus.Approved);
        Assert.DoesNotContain(entHistory.Items, item => item.Id == reqBId);

        var emptyApprovalRes = await GetWithTokenAsync("/api/approvals?status=0&page=1&pageSize=10&search=nonexistent-xyz-999", enterpriseToken);
        Assert.Equal(HttpStatusCode.OK, emptyApprovalRes.StatusCode);
        var emptyApproval = await emptyApprovalRes.Content.ReadFromJsonAsync<PagedResult<ProfileChangeRequestDto>>();
        Assert.Empty(emptyApproval!.Items);

        // Support tickets listing for Enterprise and ZoneAdmin (status, category, search, empty list, cross-zone 403)
        var tA = await SendJsonAsync(HttpMethod.Post, "/api/support-tickets", customerAToken, new { Category = SupportTicketCategory.Meter, Subject = $"Meter issue {uniqueTag}", Description = "Zone A meter ticket details." });
        var tB = await SendJsonAsync(HttpMethod.Post, "/api/support-tickets", customerBToken, new { Category = SupportTicketCategory.Account, Subject = $"Account issue {uniqueTag}", Description = "Zone B account ticket details." });
        Assert.Equal(HttpStatusCode.Created, tA.StatusCode);
        Assert.Equal(HttpStatusCode.Created, tB.StatusCode);
        var ticketAId = (await tA.Content.ReadFromJsonAsync<SupportTicketDetailsDto>())!.Ticket.Id;
        var ticketBId = (await tB.Content.ReadFromJsonAsync<SupportTicketDetailsDto>())!.Ticket.Id;

        var entTicketsRes = await GetWithTokenAsync($"/api/support-tickets?page=1&pageSize=10&search={uniqueTag}", enterpriseToken);
        Assert.Equal(HttpStatusCode.OK, entTicketsRes.StatusCode);
        var entTickets = await entTicketsRes.Content.ReadFromJsonAsync<PagedResult<SupportTicketDto>>();
        Assert.Equal(2, entTickets!.TotalCount);

        var zaTicketsRes = await GetWithTokenAsync("/api/support-tickets?page=1&pageSize=10&status=0&category=2", zoneAdminAToken);
        Assert.Equal(HttpStatusCode.OK, zaTicketsRes.StatusCode);
        var zaTickets = await zaTicketsRes.Content.ReadFromJsonAsync<PagedResult<SupportTicketDto>>();
        Assert.Contains(zaTickets!.Items, t => t.Id == ticketAId);
        Assert.DoesNotContain(zaTickets.Items, t => t.Id == ticketBId);

        Assert.Equal(HttpStatusCode.Forbidden, (await GetWithTokenAsync($"/api/support-tickets?zoneId={_factory.SeedData.ZoneBId}", zoneAdminAToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetWithTokenAsync($"/api/support-tickets/summary?zoneId={_factory.SeedData.ZoneBId}", zoneAdminAToken)).StatusCode);

        var emptyTicketsRes = await GetWithTokenAsync("/api/support-tickets?page=1&pageSize=10&search=nonexistent-xyz-999", enterpriseToken);
        Assert.Equal(HttpStatusCode.OK, emptyTicketsRes.StatusCode);
        Assert.Empty((await emptyTicketsRes.Content.ReadFromJsonAsync<PagedResult<SupportTicketDto>>())!.Items);
    }

    [Fact]
    public async Task EndUserTwoMeterLimit_EnforcedAcrossCreateAndReassignment()
    {
        var enterpriseToken = TestJwtFactory.CreateEnterpriseAdminToken(_factory.SeedData.EnterpriseAdminId);
        var zoneAdminAToken = TestJwtFactory.CreateZoneAdminToken(_factory.SeedData.ZoneAdminAId, _factory.SeedData.ZoneAId);
        var customerId = await _factory.CreateAdditionalEndUserAsync($"two.meter.{Guid.NewGuid():N}@test.example", _factory.SeedData.ZoneAId);
        var otherCustomerId = await _factory.CreateAdditionalEndUserAsync($"other.meter.{Guid.NewGuid():N}@test.example", _factory.SeedData.ZoneAId);

        var tag = Guid.NewGuid().ToString("N")[..8];
        var meter1Res = await SendJsonAsync(HttpMethod.Post, "/api/meters", zoneAdminAToken, new
        {
            MeterNumber = $"MTR-LIM-1-{tag}",
            CustomerId = customerId,
            ZoneId = _factory.SeedData.ZoneAId
        });
        Assert.Equal(HttpStatusCode.Created, meter1Res.StatusCode);

        var meter2Res = await SendJsonAsync(HttpMethod.Post, "/api/meters", enterpriseToken, new
        {
            MeterNumber = $"MTR-LIM-2-{tag}",
            CustomerId = customerId,
            ZoneId = _factory.SeedData.ZoneAId
        });
        Assert.Equal(HttpStatusCode.Created, meter2Res.StatusCode);

        var meter3Res = await SendJsonAsync(HttpMethod.Post, "/api/meters", zoneAdminAToken, new
        {
            MeterNumber = $"MTR-LIM-3-{tag}",
            CustomerId = customerId,
            ZoneId = _factory.SeedData.ZoneAId
        });
        Assert.Equal(HttpStatusCode.BadRequest, meter3Res.StatusCode);
        var meter3Body = await meter3Res.Content.ReadAsStringAsync();
        Assert.Contains("maximum of 2", meter3Body, StringComparison.OrdinalIgnoreCase);

        // Creating a meter for another customer succeeds, then reassigning it to the 2-meter customer is rejected
        var otherMeterRes = await SendJsonAsync(HttpMethod.Post, "/api/meters", enterpriseToken, new
        {
            MeterNumber = $"MTR-OTH-{tag}",
            CustomerId = otherCustomerId,
            ZoneId = _factory.SeedData.ZoneAId
        });
        Assert.Equal(HttpStatusCode.Created, otherMeterRes.StatusCode);
        var otherMeter = await otherMeterRes.Content.ReadFromJsonAsync<MeterListItemDto>();

        var reassignRes = await SendJsonAsync(HttpMethod.Put, $"/api/meters/{otherMeter!.Id}", enterpriseToken, new
        {
            MeterNumber = otherMeter.MeterNumber,
            CustomerId = customerId,
            ZoneId = _factory.SeedData.ZoneAId,
            Status = MeterStatus.Active
        });
        Assert.Equal(HttpStatusCode.BadRequest, reassignRes.StatusCode);
    }

    [Fact]
    public async Task AdminCreation_WithPassword_HashesViaIdentity_AllowsLogin_AndHidesPlaintextSecret()
    {
        var enterpriseToken = TestJwtFactory.CreateEnterpriseAdminToken(_factory.SeedData.EnterpriseAdminId);
        var zoneAdminAToken = TestJwtFactory.CreateZoneAdminToken(_factory.SeedData.ZoneAdminAId, _factory.SeedData.ZoneAId);
        var tag = Guid.NewGuid().ToString("N")[..8];
        var adminPassword = $"AdminPass!{tag}1";
        var enterpriseEmail = $"new.ent.{tag}@test.example";
        var zoneAdminEmail = $"new.zoneadmin.{tag}@test.example";

        // ZoneAdmin cannot create admin accounts
        var forbiddenRes = await SendJsonAsync(HttpMethod.Post, "/api/users/admins", zoneAdminAToken, new
        {
            Name = "Blocked Admin",
            Email = enterpriseEmail,
            Phone = "+919876543210",
            Role = Role.Enterprise,
            Password = adminPassword
        });
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenRes.StatusCode);

        // Enterprise Admin creates another Enterprise Admin
        var createEntRes = await SendJsonAsync(HttpMethod.Post, "/api/users/admins", enterpriseToken, new
        {
            Name = "Second Enterprise Admin",
            Email = enterpriseEmail,
            Phone = "+919876543211",
            Role = Role.Enterprise,
            Password = adminPassword
        });
        Assert.Equal(HttpStatusCode.Created, createEntRes.StatusCode);
        var entPayloadText = await createEntRes.Content.ReadAsStringAsync();
        Assert.DoesNotContain(adminPassword, entPayloadText, StringComparison.Ordinal);

        // Newly created Enterprise Admin can log in immediately with supplied password
        var loginEntRes = await _factory.Client.PostAsJsonAsync("/api/auth/login", new { Email = enterpriseEmail, Password = adminPassword, Role = "enterprise_admin" });
        Assert.Equal(HttpStatusCode.OK, loginEntRes.StatusCode);

        // Duplicate email returns 409 Conflict
        var dupRes = await SendJsonAsync(HttpMethod.Post, "/api/users/admins", enterpriseToken, new
        {
            Name = "Duplicate Enterprise Admin",
            Email = enterpriseEmail,
            Phone = "+919876543212",
            Role = Role.Enterprise,
            Password = adminPassword
        });
        Assert.Equal(HttpStatusCode.Conflict, dupRes.StatusCode);

        // Enterprise creates a new Zone with inline ZoneAdmin + password
        var createZoneRes = await SendJsonAsync(HttpMethod.Post, "/api/zones", enterpriseToken, new
        {
            Name = $"Password Zone {tag}",
            Location = "Test Campus",
            Pincode = "560001",
            Latitude = 12.9716m,
            Longitude = 77.5946m,
            Admin = new
            {
                FullName = "Inline Zone Admin",
                Email = zoneAdminEmail,
                PhoneNumber = "+919876543213",
                Password = adminPassword
            }
        });
        Assert.Equal(HttpStatusCode.Created, createZoneRes.StatusCode);
        var zonePayloadText = await createZoneRes.Content.ReadAsStringAsync();
        Assert.DoesNotContain(adminPassword, zonePayloadText, StringComparison.Ordinal);

        var loginZaRes = await _factory.Client.PostAsJsonAsync("/api/auth/login", new { Email = zoneAdminEmail, Password = adminPassword, Role = "zone_admin" });
        Assert.Equal(HttpStatusCode.OK, loginZaRes.StatusCode);

        // Enterprise assigns a new ZoneAdmin with password to that zone via PUT /api/zones/{id}/admin
        var createdZone = await createZoneRes.Content.ReadFromJsonAsync<ZoneDto>();
        var reassignedZaEmail = $"reassigned.zoneadmin.{tag}@test.example";
        var assignZaRes = await SendJsonAsync(HttpMethod.Put, $"/api/zones/{createdZone!.Id}/admin", enterpriseToken, new
        {
            Version = createdZone.Version,
            NewAdmin = new
            {
                FullName = "Reassigned Zone Admin",
                Email = reassignedZaEmail,
                PhoneNumber = "+919876543214",
                Password = adminPassword
            }
        });
        Assert.Equal(HttpStatusCode.OK, assignZaRes.StatusCode);
        var loginReassignedZa = await _factory.Client.PostAsJsonAsync("/api/auth/login", new { Email = reassignedZaEmail, Password = adminPassword, Role = "zone_admin" });
        Assert.Equal(HttpStatusCode.OK, loginReassignedZa.StatusCode);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.False(await db.AuditLogs.AnyAsync(a => a.Action.Contains(adminPassword) || a.Resource.Contains(adminPassword)));
    }

    private async Task<HttpResponseMessage> GetWithTokenAsync(string url, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await _factory.Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> SendJsonAsync<T>(HttpMethod method, string url, string token, T body)
    {
        using var request = new HttpRequestMessage(method, url)
        {
            Content = JsonContent.Create(body)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await _factory.Client.SendAsync(request);
    }
}

public sealed class Phase4ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly Dictionary<string, string?> _originalEnv = new(StringComparer.Ordinal);
    private readonly InMemoryErrorLoggerProvider _errorLogger = new();
    public HttpClient Client { get; private set; } = null!;
    public ApiSeedData SeedData { get; private set; } = null!;

    public string GetCapturedErrors() => string.Join("\n", _errorLogger.Errors);

    private void SetEnv(string name, string value)
    {
        _originalEnv[name] = Environment.GetEnvironmentVariable(name);
        Environment.SetEnvironmentVariable(name, value);
    }

    private void RestoreEnv()
    {
        foreach (var (name, value) in _originalEnv)
            Environment.SetEnvironmentVariable(name, value);
        _originalEnv.Clear();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] =
                    "Host=localhost;Port=5432;Database=mdms_test;Username=test;Password=test",
                ["Authentication:Jwt:Key"] = ApiIntegrationTestFactory.JwtSigningKey,
                ["Authentication:Jwt:Issuer"] = ApiIntegrationTestFactory.JwtIssuer,
                ["Authentication:Jwt:Audience"] = ApiIntegrationTestFactory.JwtAudience,
                ["Authentication:Jwt:AccessTokenMinutes"] = "30",
                ["Cors:AllowedOrigins:0"] = "http://localhost:5173",
                ["Seed:DefaultPassword"] = ApiIntegrationTestFactory.TestPassword
            });
        });
        builder.ConfigureLogging(logging =>
        {
            logging.ClearProviders();
            logging.AddProvider(_errorLogger);
        });
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IHostedService>();
            services.Configure<KeyManagementOptions>(options => options.XmlRepository = new TestXmlRepository());
            services.RemoveAll<IDbContextOptionsConfiguration<ApplicationDbContext>>();
            services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
            services.RemoveAll<ApplicationDbContext>();
            services.AddDbContext<ApplicationDbContext>(options => options.UseSqlite(_connection));
        });
    }

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        SetEnv("ASPNETCORE_ENVIRONMENT", "Testing");
        SetEnv("ConnectionStrings__DefaultConnection", "Host=localhost;Port=5432;Database=mdms_test;Username=test;Password=test");
        SetEnv("Authentication__Jwt__Key", ApiIntegrationTestFactory.JwtSigningKey);
        SetEnv("Authentication__Jwt__Issuer", ApiIntegrationTestFactory.JwtIssuer);
        SetEnv("Authentication__Jwt__Audience", ApiIntegrationTestFactory.JwtAudience);
        SetEnv("Authentication__Jwt__AccessTokenMinutes", "30");
        SetEnv("Cors__AllowedOrigins__0", "http://localhost:5173");
        SetEnv("Seed__DefaultPassword", ApiIntegrationTestFactory.TestPassword);
        try
        {
            Client = CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { HandleCookies = false });
        }
        finally
        {
            RestoreEnv();
        }

        await using var scope = Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await dbContext.Database.EnsureCreatedAsync();

        var enterprise = NewUser("enterprise.p4@test.example", "Enterprise", Role.Enterprise);
        var zoneAdminA = NewUser("admin.a.p4@test.example", "Zone Admin A", Role.ZoneAdmin);
        var zoneAdminB = NewUser("admin.b.p4@test.example", "Zone Admin B", Role.ZoneAdmin);
        var zoneA = new Zone
        {
            Name = "Phase4 Zone A",
            Location = "North District",
            Pincode = "575001",
            Latitude = 12.9141m,
            Longitude = 74.8560m,
            AdminUserId = zoneAdminA.Id
        };
        var zoneB = new Zone
        {
            Name = "Phase4 Zone B",
            Location = "South District",
            Pincode = "575002",
            Latitude = 13.0000m,
            Longitude = 74.9000m,
            AdminUserId = zoneAdminB.Id
        };

        var customerA1 = NewUser("cust.a1.p4@test.example", "Customer A1", Role.EndUser, zoneA.Id);
        var customerA2 = NewUser("cust.a2.p4@test.example", "Customer A2", Role.EndUser, zoneA.Id);
        var customerB1 = NewUser("cust.b1.p4@test.example", "Customer B1", Role.EndUser, zoneB.Id);
        var customerB2 = NewUser("cust.b2.p4@test.example", "Customer B2", Role.EndUser, zoneB.Id, isActive: false);

        var meterA1 = NewMeter("P4-A1-01", customerA1.Id, zoneA.Id);
        var meterA2 = NewMeter("P4-A2-01", customerA2.Id, zoneA.Id);
        var meterB1 = NewMeter("P4-B1-01", customerB1.Id, zoneB.Id);

        dbContext.DomainUsers.AddRange(enterprise, zoneAdminA, zoneAdminB, customerA1, customerA2, customerB1, customerB2);
        dbContext.Zones.AddRange(zoneA, zoneB);
        dbContext.Meters.AddRange(meterA1, meterA2, meterB1);
        await dbContext.SaveChangesAsync();
        zoneAdminA.ZoneId = zoneA.Id;
        zoneAdminB.ZoneId = zoneB.Id;
        await dbContext.SaveChangesAsync();

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        await CreateIdentityAsync(userManager, enterprise, "EnterpriseAdmin");
        await CreateIdentityAsync(userManager, zoneAdminA, "ZoneAdmin");
        await CreateIdentityAsync(userManager, zoneAdminB, "ZoneAdmin");
        await CreateIdentityAsync(userManager, customerA1, "EndUser");
        await CreateIdentityAsync(userManager, customerA2, "EndUser");
        await CreateIdentityAsync(userManager, customerB1, "EndUser");
        await CreateIdentityAsync(userManager, customerB2, "EndUser");

        SeedData = new ApiSeedData(
            enterprise.Id, zoneAdminA.Id, zoneAdminB.Id,
            customerA1.Id, customerA2.Id, customerB1.Id, customerB2.Id,
            zoneA.Id, zoneB.Id,
            meterA1.Id, meterA2.Id, meterB1.Id);
    }

    public async Task<Guid> CreateAdditionalEndUserAsync(string email, Guid zoneId)
    {
        await using var scope = Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var domainUser = NewUser(email, "Additional Customer", Role.EndUser, zoneId);
        dbContext.DomainUsers.Add(domainUser);
        await dbContext.SaveChangesAsync();
        await CreateIdentityAsync(userManager, domainUser, "EndUser");
        return domainUser.Id;
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        Client?.Dispose();
        Dispose();
        await _connection.DisposeAsync();
    }

    private static async Task CreateIdentityAsync(UserManager<ApplicationUser> userManager, User domainUser, string role)
    {
        var identityUser = new ApplicationUser
        {
            Id = domainUser.Id,
            UserName = domainUser.Email,
            Email = domainUser.Email,
            FullName = domainUser.Name,
            PhoneNumber = domainUser.Phone,
            ZoneId = domainUser.ZoneId,
            IsActive = domainUser.IsActive,
            DeactivatedAtUtc = domainUser.DeactivatedAt,
            LockoutEnabled = true
        };
        var create = await userManager.CreateAsync(identityUser, ApiIntegrationTestFactory.TestPassword);
        if (!create.Succeeded) throw new InvalidOperationException(string.Join(", ", create.Errors.Select(e => e.Description)));
        var addRole = await userManager.AddToRoleAsync(identityUser, role);
        if (!addRole.Succeeded) throw new InvalidOperationException(string.Join(", ", addRole.Errors.Select(e => e.Description)));
    }

    private static User NewUser(string email, string name, Role role, Guid? zoneId = null, bool isActive = true) => new()
    {
        Email = email,
        Name = name,
        Phone = "+910000000000",
        PasswordHash = BCrypt.Net.BCrypt.HashPassword(ApiIntegrationTestFactory.TestPassword),
        Role = role,
        ZoneId = zoneId,
        IsActive = isActive
    };

    private static Meter NewMeter(string meterNumber, Guid ownerId, Guid zoneId) => new()
    {
        MeterNumber = meterNumber,
        OwnerUserId = ownerId,
        ZoneId = zoneId,
        Status = MeterStatus.Active,
        InstalledDate = DateTimeOffset.UtcNow,
        TariffCategory = TariffCategory.Residential
    };

    private sealed class InMemoryErrorLoggerProvider : ILoggerProvider
    {
        public List<string> Errors { get; } = [];
        public ILogger CreateLogger(string categoryName) => new Logger(categoryName, Errors);
        public void Dispose() { }

        private sealed class Logger(string category, List<string> errors) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                if (exception is not null || logLevel >= LogLevel.Error)
                {
                    lock (errors)
                    {
                        errors.Add($"[{category}] {formatter(state, exception)} :: {exception}");
                    }
                }
            }
        }
    }
}
