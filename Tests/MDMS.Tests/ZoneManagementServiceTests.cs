using MDMS.Application.Accounts;
using MDMS.Application.Zones;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Accounts;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MDMS.Tests;

public sealed class ZoneManagementServiceTests
{
    [Fact]
    public async Task CreateWithAdminCreatesPasswordlessIdentityUserAndAuditsTheZone()
    {
        await using var fixture = await ZoneFixture.CreateAsync();

        var result = await fixture.Service.CreateAsync(new CreateZoneCommand(
            "  North  ",
            "  North District  ",
            "575001",
            12.9141m,
            74.8560m,
            "  Service area  ",
            new ZoneAdminAssignment(" Zone Admin ", "zone.admin@example.test", null)));

        Assert.Equal(ZoneManagementOutcome.Success, result.Outcome);
        Assert.NotNull(result.Value);
        Assert.Equal("North", result.Value.Name);
        Assert.Equal("North District", result.Value.Location);
        Assert.Equal("Zone Admin", result.Value.AdminName);
        Assert.Equal(12.9141m, result.Value.Latitude);

        var identityAdmin = await fixture.UserManager.FindByEmailAsync("zone.admin@example.test");
        Assert.NotNull(identityAdmin);
        Assert.Null(identityAdmin.PasswordHash);
        Assert.Equal(result.Value.Id, identityAdmin.ZoneId);
        Assert.Equal(new[] { "ZoneAdmin" }, await fixture.UserManager.GetRolesAsync(identityAdmin));
        Assert.Equal(new[] { identityAdmin.Id }, fixture.PasswordWorkflow.SetupUserIds);
        Assert.Empty(await fixture.DbContext.DomainUsers.Where(user => user.Id == identityAdmin.Id).ToListAsync());

        var audits = await fixture.DbContext.AuditLogs.OrderBy(audit => audit.Action).ToListAsync();
        Assert.Collection(audits,
            audit =>
            {
                Assert.Equal("User.Created", audit.Action);
                Assert.Equal(fixture.ActorId, audit.UserId);
                Assert.Equal($"User:{identityAdmin.Id}", audit.Resource);
            },
            audit =>
            {
                Assert.Equal("Zone.Created", audit.Action);
                Assert.Equal(fixture.ActorId, audit.UserId);
                Assert.Equal($"Zone/{result.Value.Id}", audit.Resource);
                Assert.Equal(AuditLogStatus.Success, audit.Status);
                Assert.Equal(TimeSpan.Zero, audit.Timestamp.Offset);
            });
    }

    [Fact]
    public async Task CreateWithoutAdminLeavesZoneUnassigned()
    {
        await using var fixture = await ZoneFixture.CreateAsync();

        var result = await fixture.Service.CreateAsync(new CreateZoneCommand(
            "North",
            "North District",
            "575001",
            12.9141m,
            74.8560m,
            null,
            null));

        Assert.Equal(ZoneManagementOutcome.Success, result.Outcome);
        Assert.NotNull(result.Value);
        Assert.Null(result.Value.AdminName);
        Assert.Null((await fixture.DbContext.Zones.SingleAsync(zone => zone.Id == result.Value.Id)).AdminUserId);
        Assert.Empty(fixture.PasswordWorkflow.SetupUserIds);
    }

    [Fact]
    public async Task DeactivationPreviewsAffectedMetersAndRequiresMatchingConfirmation()
    {
        await using var fixture = await ZoneFixture.CreateAsync();
        var zone = await fixture.CreateZoneWithMetersAsync();
        var version = await fixture.DbContext.Zones
            .Where(item => item.Id == zone.Id)
            .Select(item => item.Version)
            .SingleAsync();

        var preview = await fixture.Service.ChangeStatusAsync(new ChangeZoneStatusCommand(
            zone.Id,
            ZoneStatus.Inactive,
            version,
            ConfirmDeactivation: false,
            ExpectedAffectedMeters: null));

        Assert.Equal(ZoneManagementOutcome.ConfirmationRequired, preview.Outcome);
        Assert.NotNull(preview.Value);
        Assert.Equal(2, preview.Value.AffectedMeters);
        Assert.True(preview.Value.ConfirmationRequired);
        Assert.Equal(ZoneStatus.Active, preview.Value.Zone.Status);
        Assert.Empty(await fixture.DbContext.AuditLogs.ToListAsync());

        var confirmed = await fixture.Service.ChangeStatusAsync(new ChangeZoneStatusCommand(
            zone.Id,
            ZoneStatus.Inactive,
            preview.Value.Zone.Version,
            ConfirmDeactivation: true,
            ExpectedAffectedMeters: preview.Value.AffectedMeters));

        Assert.Equal(ZoneManagementOutcome.Success, confirmed.Outcome);
        Assert.NotNull(confirmed.Value);
        Assert.Equal(2, confirmed.Value.AffectedMeters);
        Assert.False(confirmed.Value.ConfirmationRequired);
        Assert.Equal(ZoneStatus.Inactive, confirmed.Value.Zone.Status);

        var meterStatuses = await fixture.DbContext.Meters
            .OrderBy(meter => meter.MeterNumber)
            .Select(meter => meter.Status)
            .ToListAsync();
        Assert.Equal(
            [MeterStatus.Inactive, MeterStatus.Inactive, MeterStatus.Retired],
            meterStatuses);

        var audit = await fixture.DbContext.AuditLogs.SingleAsync();
        Assert.Equal("Zone.Deactivated", audit.Action);
        Assert.Equal(AuditLogStatus.Success, audit.Status);
    }

    [Fact]
    public async Task DeactivationWithStaleMeterCountReturnsFreshPreviewWithoutChangingState()
    {
        await using var fixture = await ZoneFixture.CreateAsync();
        var zone = await fixture.CreateZoneWithMetersAsync();
        var version = await fixture.DbContext.Zones
            .Where(item => item.Id == zone.Id)
            .Select(item => item.Version)
            .SingleAsync();

        var result = await fixture.Service.ChangeStatusAsync(new ChangeZoneStatusCommand(
            zone.Id,
            ZoneStatus.Inactive,
            version,
            ConfirmDeactivation: true,
            ExpectedAffectedMeters: 99));

        Assert.Equal(ZoneManagementOutcome.ConfirmationRequired, result.Outcome);
        Assert.Equal(2, result.Value!.AffectedMeters);
        Assert.Equal(ZoneStatus.Active, result.Value.Zone.Status);
        Assert.All(
            await fixture.DbContext.Meters.ToListAsync(),
            meter => Assert.NotEqual(MeterStatus.Inactive, meter.Status));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task DeactivationWithZeroOrOneActiveMeterPreviewsCountAndCompletesOnConfirm(int activeCount)
    {
        await using var fixture = await ZoneFixture.CreateAsync();
        var zone = await fixture.CreateZoneWithActiveMetersAsync(activeCount);
        var version = await fixture.DbContext.Zones
            .Where(item => item.Id == zone.Id)
            .Select(item => item.Version)
            .SingleAsync();

        var preview = await fixture.Service.ChangeStatusAsync(new ChangeZoneStatusCommand(
            zone.Id,
            ZoneStatus.Inactive,
            version,
            ConfirmDeactivation: false,
            ExpectedAffectedMeters: null));

        Assert.Equal(ZoneManagementOutcome.ConfirmationRequired, preview.Outcome);
        Assert.NotNull(preview.Value);
        Assert.Equal(activeCount, preview.Value.AffectedMeters);
        Assert.True(preview.Value.ConfirmationRequired);
        Assert.False(preview.Value.Changed);
        Assert.Equal(ZoneStatus.Active, preview.Value.Zone.Status);

        var confirmed = await fixture.Service.ChangeStatusAsync(new ChangeZoneStatusCommand(
            zone.Id,
            ZoneStatus.Inactive,
            preview.Value.Zone.Version,
            ConfirmDeactivation: true,
            ExpectedAffectedMeters: preview.Value.AffectedMeters));

        Assert.Equal(ZoneManagementOutcome.Success, confirmed.Outcome);
        Assert.NotNull(confirmed.Value);
        Assert.Equal(activeCount, confirmed.Value.AffectedMeters);
        Assert.False(confirmed.Value.ConfirmationRequired);
        Assert.True(confirmed.Value.Changed);
        Assert.Equal(ZoneStatus.Inactive, confirmed.Value.Zone.Status);
    }

    [Fact]
    public async Task UpdateRejectsAnOldXminVersionWithConflictAudit()
    {
        await using var fixture = await ZoneFixture.CreateAsync();
        var zone = await fixture.CreateZoneWithMetersAsync();

        var result = await fixture.Service.UpdateAsync(new UpdateZoneCommand(
            zone.Id,
            "Changed",
            "Changed location",
            "575001",
            13m,
            75m,
            null,
            Version: uint.MaxValue));

        Assert.Equal(ZoneManagementOutcome.Conflict, result.Outcome);
        Assert.Equal("North", (await fixture.DbContext.Zones.FindAsync(zone.Id))!.Name);
        var audit = await fixture.DbContext.AuditLogs.SingleAsync();
        Assert.Equal("Zone.Updated", audit.Action);
        Assert.Equal(AuditLogStatus.Failure, audit.Status);
    }

    private sealed class ZoneFixture(
        SqliteConnection connection,
        ServiceProvider serviceProvider,
        AsyncServiceScope scope,
        Guid actorId,
        RecordingPasswordWorkflow passwordWorkflow) : IAsyncDisposable
    {
        public Guid ActorId { get; } = actorId;
        public ApplicationDbContext DbContext { get; } =
            scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        public UserManager<ApplicationUser> UserManager { get; } =
            scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        public IZoneManagementService Service { get; } =
            scope.ServiceProvider.GetRequiredService<IZoneManagementService>();
        public RecordingPasswordWorkflow PasswordWorkflow { get; } = passwordWorkflow;

        public static async Task<ZoneFixture> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var actorId = Guid.NewGuid();
            var passwordWorkflow = new RecordingPasswordWorkflow();
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddDataProtection();
            services.AddSingleton<TimeProvider>(TimeProvider.System);
            services.AddSingleton<MDMS.Application.Access.ICurrentUser>(
                new TestCurrentUser(Role.Enterprise, actorId));
            services.AddSingleton<IPasswordWorkflowService>(passwordWorkflow);
            services.AddDbContext<ApplicationDbContext>(options => options.UseSqlite(connection));
            services.AddIdentityCore<ApplicationUser>()
                .AddRoles<IdentityRole<Guid>>()
                .AddEntityFrameworkStores<ApplicationDbContext>();
            services.AddScoped<IZoneManagementService, ZoneManagementService>();

            var serviceProvider = services.BuildServiceProvider();
            var scope = serviceProvider.CreateAsyncScope();
            var fixture = new ZoneFixture(
                connection,
                serviceProvider,
                scope,
                actorId,
                passwordWorkflow);
            await fixture.DbContext.Database.EnsureCreatedAsync();
            fixture.DbContext.DomainUsers.Add(new User
            {
                Id = actorId,
                Role = Role.Enterprise,
                Name = "Enterprise Admin",
                Email = "enterprise.admin@example.test",
                PasswordHash = "legacy-hash",
                Phone = "+910000000000"
            });
            await fixture.DbContext.SaveChangesAsync();
            var actor = new ApplicationUser
            {
                Id = actorId,
                UserName = "enterprise.admin@example.test",
                Email = "enterprise.admin@example.test",
                NormalizedUserName = "ENTERPRISE.ADMIN@EXAMPLE.TEST",
                NormalizedEmail = "ENTERPRISE.ADMIN@EXAMPLE.TEST",
                FullName = "Enterprise Admin",
                LockoutEnabled = true
            };
            await fixture.UserManager.CreateAsync(actor);
            await fixture.UserManager.AddToRoleAsync(actor, "EnterpriseAdmin");
            return fixture;
        }

        public async Task<Zone> CreateZoneWithMetersAsync()
        {
            var owner = new User
            {
                Role = Role.EndUser,
                ZoneId = null,
                Name = "Meter Owner",
                Email = "meter.owner@example.test",
                PasswordHash = "legacy-hash",
                Phone = "+910000000001"
            };
            DbContext.DomainUsers.Add(owner);
            await DbContext.SaveChangesAsync();

            var zone = new Zone
            {
                Name = "North",
                Location = "North District",
                Pincode = "575001",
                Latitude = 12.9141m,
                Longitude = 74.8560m,
                AdminUserId = null
            };
            DbContext.Zones.Add(zone);
            await DbContext.SaveChangesAsync();

            owner.ZoneId = zone.Id;
            await CreateIdentityUserAsync(owner, "EndUser", zone.Id);
            DbContext.Meters.AddRange(
                NewMeter("ACTIVE-001", owner.Id, zone.Id, MeterStatus.Active),
                NewMeter("ACTIVE-002", owner.Id, zone.Id, MeterStatus.Active),
                NewMeter("RETIRED-001", owner.Id, zone.Id, MeterStatus.Retired));
            await DbContext.SaveChangesAsync();
            return zone;
        }

        public async Task<Zone> CreateZoneWithActiveMetersAsync(int activeCount)
        {
            var owner = new User
            {
                Role = Role.EndUser,
                ZoneId = null,
                Name = "Meter Owner",
                Email = $"meter.owner.{Guid.NewGuid():N}@example.test",
                PasswordHash = "legacy-hash",
                Phone = "+910000000001"
            };
            DbContext.DomainUsers.Add(owner);
            await DbContext.SaveChangesAsync();

            var zone = new Zone
            {
                Name = $"Zone-{activeCount}",
                Location = "District",
                Pincode = "575001",
                Latitude = 12.9141m,
                Longitude = 74.8560m,
                AdminUserId = null
            };
            DbContext.Zones.Add(zone);
            await DbContext.SaveChangesAsync();

            owner.ZoneId = zone.Id;
            await CreateIdentityUserAsync(owner, "EndUser", zone.Id);
            for (var i = 0; i < activeCount; i++)
            {
                DbContext.Meters.Add(NewMeter($"ACTIVE-{i + 1:000}", owner.Id, zone.Id, MeterStatus.Active));
            }

            await DbContext.SaveChangesAsync();
            return zone;
        }

        private async Task CreateIdentityUserAsync(User user, string role, Guid? zoneId = null)
        {
            var identityUser = new ApplicationUser
            {
                Id = user.Id,
                UserName = user.Email,
                Email = user.Email,
                NormalizedUserName = user.Email.ToUpperInvariant(),
                NormalizedEmail = user.Email.ToUpperInvariant(),
                FullName = user.Name,
                ZoneId = zoneId,
                PhoneNumber = user.Phone,
                LockoutEnabled = true
            };
            await UserManager.CreateAsync(identityUser);
            await UserManager.AddToRoleAsync(identityUser, role);
        }

        public async ValueTask DisposeAsync()
        {
            await scope.DisposeAsync();
            await serviceProvider.DisposeAsync();
            await connection.DisposeAsync();
        }
    }

    private sealed class RecordingPasswordWorkflow : IPasswordWorkflowService
    {
        public List<Guid> SetupUserIds { get; } = [];

        public Task RequestPasswordResetAsync(string email, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<PasswordWorkflowResult> ResetPasswordAsync(
            string token,
            string newPassword,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task SendAccountSetupLinkAsync(Guid userId, CancellationToken cancellationToken = default, string? invitedBy = null)
        {
            SetupUserIds.Add(userId);
            return Task.CompletedTask;
        }

        public Task<PreparedAccountSetupInvite> PrepareAccountSetupInviteAsync(
            Guid userId, string? invitedBy = null, CancellationToken cancellationToken = default)
        {
            SetupUserIds.Add(userId);
            return Task.FromResult(new PreparedAccountSetupInvite("test@example.test", "invite", "body"));
        }

        public Task QueueAccountSetupInviteAsync(
            PreparedAccountSetupInvite invitation, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<PasswordWorkflowResult> CompleteAccountSetupAsync(
            string email,
            string encodedToken,
            string newPassword,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<PasswordWorkflowResult> ChangePasswordAsync(
            Guid userId,
            string currentPassword,
            string newPassword,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private static Meter NewMeter(string number, Guid ownerId, Guid zoneId, MeterStatus status) => new()
    {
        MeterNumber = number,
        OwnerUserId = ownerId,
        ZoneId = zoneId,
        Status = status,
        InstalledDate = DateTimeOffset.UtcNow,
        TariffCategory = TariffCategory.Residential
    };
}
