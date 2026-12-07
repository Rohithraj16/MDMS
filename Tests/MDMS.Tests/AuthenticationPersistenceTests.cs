using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Identity;
using MDMS.Infrastructure.Persistence.Seed;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MDMS.Tests;

public sealed class AuthenticationPersistenceTests
{
    [Fact]
    public async Task SaveChanges_NormalizesEmailAndUtcTimestamps_AndStoresRoleAsText()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        await using var dbContext = new ApplicationDbContext(options);
        await dbContext.Database.EnsureCreatedAsync();

        var createdAt = new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.FromHours(5.5));
        var user = new User
        {
            Name = "Email Test",
            Email = "  User@Example.Test ",
            PasswordHash = "test-hash",
            Phone = "+910000000000",
            Role = Role.EndUser,
            CreatedAt = createdAt
        };
        dbContext.DomainUsers.Add(user);
        await dbContext.SaveChangesAsync();

        Assert.Equal("user@example.test", user.Email);
        Assert.Equal(TimeSpan.Zero, user.CreatedAt.Offset);
        Assert.Equal(createdAt.ToUniversalTime(), user.CreatedAt);

        var resetToken = new PasswordResetToken
        {
            UserId = user.Id,
            TokenHash = "test-token-hash",
            CreatedAt = createdAt,
            ExpiresAt = createdAt.AddHours(1),
            UsedAt = createdAt
        };
        dbContext.Users.Add(new ApplicationUser
        {
            Id = user.Id,
            UserName = user.Email,
            NormalizedUserName = user.Email.ToUpperInvariant(),
            Email = user.Email,
            NormalizedEmail = user.Email.ToUpperInvariant(),
            FullName = user.Name,
            SecurityStamp = Guid.NewGuid().ToString("N")
        });
        dbContext.PasswordResetTokens.Add(resetToken);
        await dbContext.SaveChangesAsync();
        Assert.Equal(TimeSpan.Zero, resetToken.CreatedAt.Offset);
        Assert.Equal(TimeSpan.Zero, resetToken.ExpiresAt.Offset);
        Assert.Equal(TimeSpan.Zero, resetToken.UsedAt!.Value.Offset);

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT Role FROM Users";
        Assert.Equal(nameof(Role.EndUser), await command.ExecuteScalarAsync());
    }

    [Fact]
    public async Task SaveChanges_RejectsEmailsThatDifferOnlyByCase()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        await using var dbContext = new ApplicationDbContext(options);
        await dbContext.Database.EnsureCreatedAsync();

        dbContext.DomainUsers.Add(NewUser("duplicate@example.test"));
        await dbContext.SaveChangesAsync();
        dbContext.DomainUsers.Add(NewUser("DUPLICATE@EXAMPLE.TEST"));

        await Assert.ThrowsAsync<DbUpdateException>(() => dbContext.SaveChangesAsync());
    }

    [Fact]
    public async Task AuthenticationSeeder_CreatesHashedRoleAccountsAndDeactivatedUserIdempotently()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var demoPassword = $"SafeDemo!A1{Guid.NewGuid():N}";
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Seed:DefaultPassword"] = demoPassword
            })
            .Build();
        var serviceCollection = new ServiceCollection();
        serviceCollection.AddSingleton<IConfiguration>(configuration);
        serviceCollection.AddDbContext<ApplicationDbContext>(options => options.UseSqlite(connection));
        serviceCollection.AddIdentityCore<ApplicationUser>()
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<ApplicationDbContext>();
        await using var services = serviceCollection.BuildServiceProvider();

        await using (var scope = services.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await dbContext.Database.EnsureCreatedAsync();
            var admin = NewUser("zone.admin@example.test", Role.ZoneAdmin);
            dbContext.DomainUsers.Add(admin);
            await dbContext.SaveChangesAsync();
            dbContext.Zones.AddRange(
                NewZone("Alpha", admin.Id),
                NewZone("Beta", admin.Id));
            await dbContext.SaveChangesAsync();
        }

        await AuthenticationSeeder.SeedAsync(services);
        await AuthenticationSeeder.SeedAsync(services);

        await using var resultScope = services.CreateAsyncScope();
        var resultContext = resultScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var userManager = resultScope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var demoUsers = await resultContext.DomainUsers
            .Where(user => user.Email.EndsWith("@mdms.example.test"))
            .ToListAsync();

        Assert.Equal(1, demoUsers.Count(user => user.Role == Role.Enterprise));
        Assert.Equal(2, demoUsers.Count(user => user.Role == Role.ZoneAdmin));
        Assert.Equal(4, demoUsers.Count(user => user.Role == Role.EndUser));
        Assert.Equal(7, await resultContext.Users.CountAsync());

        var identityEnterprise = await userManager.FindByEmailAsync("enterprise.demo@mdms.example.test");
        Assert.NotNull(identityEnterprise);
        Assert.True(await userManager.CheckPasswordAsync(identityEnterprise, demoPassword));
        Assert.True(await userManager.IsInRoleAsync(identityEnterprise, "EnterpriseAdmin"));
        Assert.Single(await userManager.GetUsersInRoleAsync("EnterpriseAdmin"));
        Assert.Collection(
            await userManager.GetUsersInRoleAsync("ZoneAdmin"),
            _ => { },
            _ => { });
        Assert.Collection(
            await userManager.GetUsersInRoleAsync("EndUser"),
            _ => { },
            _ => { },
            _ => { },
            _ => { });
        Assert.All(demoUsers, user =>
        {
            Assert.StartsWith("$2", user.PasswordHash);
        });
        Assert.True(await resultContext.Zones.AnyAsync(zone => zone.Name == "Alpha"));
        Assert.True(await resultContext.Zones.AnyAsync(zone => zone.Name == "Beta"));
        Assert.Single(await resultContext.Zones.Where(zone => zone.Name == "Mangalore").ToListAsync());
        Assert.Single(await resultContext.Zones.Where(zone => zone.Name == "Udupi").ToListAsync());

        var demoZoneAdmins = demoUsers.Where(user => user.Role == Role.ZoneAdmin).ToArray();
        Assert.Equal(2, demoZoneAdmins.Select(user => user.ZoneId).Distinct().Count());
        var deactivated = Assert.Single(demoUsers, user => !user.IsActive);
        Assert.NotNull(deactivated.DeactivatedAt);
        Assert.Equal(TimeSpan.Zero, deactivated.DeactivatedAt!.Value.Offset);
        var deactivatedIdentity = await userManager.FindByIdAsync(deactivated.Id.ToString());
        Assert.NotNull(deactivatedIdentity);
        Assert.False(deactivatedIdentity.IsActive);
        Assert.True(deactivatedIdentity.LockoutEnabled);

        var activeCustomerIds = demoUsers
            .Where(user => user.Role == Role.EndUser && user.IsActive)
            .Select(user => user.Id)
            .ToArray();
        var demoMeters = await resultContext.Meters
            .Include(meter => meter.Readings)
            .Where(meter => activeCustomerIds.Contains(meter.OwnerUserId))
            .ToListAsync();
        Assert.Equal(6, demoMeters.Count);
        Assert.All(demoMeters, meter =>
        {
            Assert.Equal(MeterStatus.Active, meter.Status);
            Assert.Equal(36, meter.Readings.Count);
            Assert.All(meter.Readings, reading =>
                Assert.Equal(MeterReadingSource.Automatic, reading.Source));
        });
        var allCustomerIds = demoUsers
            .Where(user => user.Role == Role.EndUser)
            .Select(user => user.Id)
            .ToArray();
        foreach (var customerId in allCustomerIds)
        {
            var meterCount = await resultContext.Meters.CountAsync(meter => meter.OwnerUserId == customerId);
            Assert.True(meterCount >= 2);
        }
    }

    private static User NewUser(string email, Role role = Role.EndUser) => new()
    {
        Name = "Test User",
        Email = email,
        PasswordHash = "test-hash",
        Phone = "+910000000000",
        Role = role
    };

    private static Zone NewZone(string name, Guid adminId) => new()
    {
        Name = name,
        Location = "Test",
        Pincode = "575001",
        AdminUserId = adminId,
        Status = ZoneStatus.Active
    };
}
