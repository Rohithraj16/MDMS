using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MDMS.Infrastructure.Persistence.Seed;

public static class AuthenticationSeeder
{
    public static async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var serviceProvider = scope.ServiceProvider;
        var dbContext = serviceProvider.GetRequiredService<ApplicationDbContext>();
        var configuration = serviceProvider.GetRequiredService<IConfiguration>();
        var demoPassword = configuration["Authentication:DemoSeedPassword"];
        if (string.IsNullOrWhiteSpace(demoPassword))
        {
            throw new InvalidOperationException(
                "Authentication:DemoSeedPassword must be configured in Development user-secrets or environment variables.");
        }

        var zones = await dbContext.Zones
            .OrderBy(zone => zone.Name)
            .Take(2)
            .ToListAsync(cancellationToken);
        if (zones.Count < 2)
        {
            throw new InvalidOperationException(
                "At least two zones must exist before authentication demo accounts can be seeded.");
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;

        await EnsureUserAsync(
            dbContext, "enterprise.demo@mdms.example.test", "Enterprise Demo Admin",
            "+910000000001", Role.Enterprise, null, demoPassword, true, now, cancellationToken);
        var firstZoneAdmin = await EnsureUserAsync(
            dbContext, "zone.admin.one@mdms.example.test", "Zone Demo Admin One",
            "+910000000002", Role.ZoneAdmin, zones[0].Id, demoPassword, true, now, cancellationToken);
        var secondZoneAdmin = await EnsureUserAsync(
            dbContext, "zone.admin.two@mdms.example.test", "Zone Demo Admin Two",
            "+910000000003", Role.ZoneAdmin, zones[1].Id, demoPassword, true, now, cancellationToken);

        zones[0].AdminUserId = firstZoneAdmin.Id;
        zones[1].AdminUserId = secondZoneAdmin.Id;

        await EnsureUserAsync(
            dbContext, "end.user.one@mdms.example.test", "End User One",
            "+910000000004", Role.EndUser, zones[0].Id, demoPassword, true, now, cancellationToken);
        await EnsureUserAsync(
            dbContext, "end.user.two@mdms.example.test", "End User Two",
            "+910000000005", Role.EndUser, zones[1].Id, demoPassword, true, now, cancellationToken);
        await EnsureUserAsync(
            dbContext, "end.user.three@mdms.example.test", "End User Three",
            "+910000000006", Role.EndUser, zones[0].Id, demoPassword, true, now, cancellationToken);
        await EnsureUserAsync(
            dbContext, "deactivated.user@mdms.example.test", "Deactivated Demo User",
            "+910000000007", Role.EndUser, zones[1].Id, demoPassword, false, now, cancellationToken);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static async Task<User> EnsureUserAsync(
        ApplicationDbContext dbContext,
        string email,
        string name,
        string phone,
        Role role,
        Guid? zoneId,
        string password,
        bool isActive,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var normalizedEmail = User.NormalizeEmail(email);
        var existing = await dbContext.Users
            .SingleOrDefaultAsync(user => user.Email == normalizedEmail, cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        var user = new User
        {
            Name = name,
            Email = normalizedEmail,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
            Phone = phone,
            Role = role,
            ZoneId = zoneId,
            IsActive = isActive,
            CreatedAt = now,
            DeactivatedAt = isActive ? null : now
        };
        dbContext.Users.Add(user);
        return user;
    }
}
