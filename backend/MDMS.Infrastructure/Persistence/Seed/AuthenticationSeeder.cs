using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Identity;
using Microsoft.AspNetCore.Identity;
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
        var demoPassword = configuration["Seed:DefaultPassword"];
        if (string.IsNullOrWhiteSpace(demoPassword))
        {
            throw new InvalidOperationException(
                "Seed:DefaultPassword must be configured in Development user-secrets or environment variables.");
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;

        var enterpriseAdmin = await EnsureUserAsync(
            dbContext, "enterprise.demo@mdms.example.test", "Enterprise Demo Admin",
            "+910000000001", Role.Enterprise, null, true, now, cancellationToken);
        var firstZoneAdmin = await EnsureUserAsync(
            dbContext, "zone.admin.one@mdms.example.test", "Zone Demo Admin One",
            "+910000000002", Role.ZoneAdmin, null, true, now, cancellationToken);
        var secondZoneAdmin = await EnsureUserAsync(
            dbContext, "zone.admin.two@mdms.example.test", "Zone Demo Admin Two",
            "+910000000003", Role.ZoneAdmin, null, true, now, cancellationToken);
        var firstZone = await EnsureZoneAsync(
            dbContext, "Mangalore", "Mangalore, Karnataka", "575001",
            12.9141m, 74.8560m, firstZoneAdmin.Id, cancellationToken);
        var secondZone = await EnsureZoneAsync(
            dbContext, "Udupi", "Udupi, Karnataka", "576101",
            13.3409m, 74.7421m, secondZoneAdmin.Id, cancellationToken);
        firstZoneAdmin.ZoneId = firstZone.Id;
        secondZoneAdmin.ZoneId = secondZone.Id;

        var firstEndUser = await EnsureUserAsync(
            dbContext, "end.user.one@mdms.example.test", "End User One",
            "+910000000004", Role.EndUser, firstZone.Id, true, now, cancellationToken);
        var secondEndUser = await EnsureUserAsync(
            dbContext, "end.user.two@mdms.example.test", "End User Two",
            "+910000000005", Role.EndUser, secondZone.Id, true, now, cancellationToken);
        var thirdEndUser = await EnsureUserAsync(
            dbContext, "end.user.three@mdms.example.test", "End User Three",
            "+910000000006", Role.EndUser, firstZone.Id, true, now, cancellationToken);
        var deactivatedEndUser = await EnsureUserAsync(
            dbContext, "deactivated.user@mdms.example.test", "Deactivated Demo User",
            "+910000000007", Role.EndUser, secondZone.Id, false, now, cancellationToken);

        var demoUsers = new[]
        {
            enterpriseAdmin, firstZoneAdmin, secondZoneAdmin,
            firstEndUser, secondEndUser, thirdEndUser, deactivatedEndUser
        };
        foreach (var demoUser in demoUsers)
        {
            await EnsureNotificationPreferencesAsync(dbContext, demoUser.Id, cancellationToken);
            await EnsureNotificationsAsync(dbContext, demoUser.Id, now, cancellationToken);
        }

        foreach (var endUser in new[] { firstEndUser, secondEndUser, thirdEndUser, deactivatedEndUser })
        {
            await EnsureBillsAsync(dbContext, endUser.Id, now, cancellationToken);
            await EnsureMeterDataAsync(dbContext, endUser, now, cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        var userManager = serviceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = serviceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        foreach (var demoUser in demoUsers)
        {
            await EnsureIdentityUserAsync(
                userManager,
                roleManager,
                demoUser,
                demoPassword,
                cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        Console.WriteLine("Development seed accounts:");
        foreach (var demoUser in demoUsers)
        {
            Console.WriteLine(demoUser.Email);
        }
    }

    private static async Task<Zone> EnsureZoneAsync(
        ApplicationDbContext dbContext,
        string name,
        string location,
        string pincode,
        decimal latitude,
        decimal longitude,
        Guid adminUserId,
        CancellationToken cancellationToken)
    {
        var zone = await dbContext.Zones
            .OrderBy(item => item.Id)
            .FirstOrDefaultAsync(item => item.Name == name, cancellationToken);
        if (zone is null)
        {
            zone = new Zone
            {
                Name = name,
                AdminUserId = adminUserId,
                Status = ZoneStatus.Active
            };
            dbContext.Zones.Add(zone);
        }

        zone.Name = name;
        zone.Location = location;
        zone.Pincode = pincode;
        zone.Latitude = latitude;
        zone.Longitude = longitude;
        zone.Description = $"MDMS demo service zone for {name}.";
        zone.AdminUserId = adminUserId;
        zone.Status = ZoneStatus.Active;
        await dbContext.SaveChangesAsync(cancellationToken);
        return zone;
    }

    private static async Task EnsureIdentityUserAsync(
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole<Guid>> roleManager,
        User domainUser,
        string password,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var role = domainUser.Role switch
        {
            Role.Enterprise => "EnterpriseAdmin",
            _ => domainUser.Role.ToString()
        };
        if (!await roleManager.RoleExistsAsync(role))
        {
            throw new InvalidOperationException(
                $"The required Identity role '{role}' has not been seeded.");
        }

        var identityUser = await userManager.FindByIdAsync(domainUser.Id.ToString());
        if (identityUser is null)
        {
            identityUser = new ApplicationUser
            {
                Id = domainUser.Id,
                UserName = domainUser.Email,
                Email = domainUser.Email,
                PhoneNumber = domainUser.Phone,
                FullName = domainUser.Name,
                ZoneId = domainUser.ZoneId,
                IsActive = domainUser.IsActive,
                CreatedAtUtc = domainUser.CreatedAt.ToUniversalTime(),
                DeactivatedAtUtc = domainUser.DeactivatedAt?.ToUniversalTime(),
                LockoutEnabled = true
            };
            var createResult = await userManager.CreateAsync(identityUser, password);
            EnsureIdentityResult(createResult, "create");
        }
        else
        {
            identityUser.UserName = domainUser.Email;
            identityUser.Email = domainUser.Email;
            identityUser.PhoneNumber = domainUser.Phone;
            identityUser.FullName = domainUser.Name;
            identityUser.ZoneId = domainUser.ZoneId;
            identityUser.IsActive = domainUser.IsActive;
            identityUser.CreatedAtUtc = domainUser.CreatedAt.ToUniversalTime();
            identityUser.DeactivatedAtUtc = domainUser.DeactivatedAt?.ToUniversalTime();
            identityUser.LockoutEnabled = true;
            var updateResult = await userManager.UpdateAsync(identityUser);
            EnsureIdentityResult(updateResult, "update");
            if (!await userManager.HasPasswordAsync(identityUser))
            {
                var passwordResult = await userManager.AddPasswordAsync(identityUser, password);
                EnsureIdentityResult(passwordResult, "set the initial password for");
            }
        }

        var currentRoles = await userManager.GetRolesAsync(identityUser);
        var rolesToRemove = currentRoles.Where(existingRole => existingRole != role).ToArray();
        if (rolesToRemove.Length > 0)
        {
            var removeResult = await userManager.RemoveFromRolesAsync(identityUser, rolesToRemove);
            EnsureIdentityResult(removeResult, "update role assignments for");
        }

        if (!currentRoles.Contains(role, StringComparer.Ordinal))
        {
            var addResult = await userManager.AddToRoleAsync(identityUser, role);
            EnsureIdentityResult(addResult, "assign a role to");
        }
    }

    private static void EnsureIdentityResult(IdentityResult result, string operation)
    {
        if (!result.Succeeded)
        {
            var errorCodes = string.Join(", ", result.Errors.Select(error => error.Code));
            throw new InvalidOperationException(
                $"Could not {operation} a development Identity account: {errorCodes}");
        }
    }

    private static async Task EnsureNotificationPreferencesAsync(
        ApplicationDbContext dbContext,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var existingTypes = await dbContext.UserNotificationPreferences
            .Where(preference => preference.UserId == userId)
            .Select(preference => preference.Type)
            .ToListAsync(cancellationToken);

        foreach (var type in Enum.GetValues<NotificationType>().Except(existingTypes))
        {
            dbContext.UserNotificationPreferences.Add(new UserNotificationPreference
            {
                UserId = userId,
                Type = type,
                IsEnabled = true
            });
        }
    }

    private static async Task EnsureNotificationsAsync(
        ApplicationDbContext dbContext,
        Guid userId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (await dbContext.Notifications.AnyAsync(notification => notification.UserId == userId, cancellationToken))
            return;

        dbContext.Notifications.AddRange(
            new Notification
            {
                UserId = userId,
                Type = NotificationType.Billing,
                Message = "Your latest electricity bill is ready.",
                IsRead = false,
                CreatedAt = now
            },
            new Notification
            {
                UserId = userId,
                Type = NotificationType.System,
                Message = "Your demo account is ready.",
                IsRead = true,
                CreatedAt = now.AddMinutes(-5)
            });
    }

    private static async Task EnsureBillsAsync(
        ApplicationDbContext dbContext,
        Guid customerId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var currentMonth = new DateOnly(now.Year, now.Month, 1);
        if (!await dbContext.Bills.AnyAsync(
                bill => bill.CustomerId == customerId && bill.BillingMonth == currentMonth,
                cancellationToken))
        {
            var currentBill = new Bill
            {
                CustomerId = customerId,
                BillingMonth = currentMonth,
                Amount = 42.50m,
                DueDate = currentMonth.AddDays(19),
                Status = BillStatus.Pending
            };
            dbContext.Bills.Add(currentBill);
            dbContext.BillDays.AddRange(
                new BillDay
                {
                    BillId = currentBill.Id,
                    Date = currentMonth,
                    Reading = 100m,
                    Consumption = 5m,
                    Cost = 20m
                },
                new BillDay
                {
                    BillId = currentBill.Id,
                    Date = currentMonth.AddDays(1),
                    Reading = 105m,
                    Consumption = 5m,
                    Cost = 22.50m
                });
        }

        var previousMonth = currentMonth.AddMonths(-1);
        if (!await dbContext.Bills.AnyAsync(
                bill => bill.CustomerId == customerId && bill.BillingMonth == previousMonth,
                cancellationToken))
        {
            var dueDate = previousMonth.AddDays(19);
            var paidBill = new Bill
            {
                CustomerId = customerId,
                BillingMonth = previousMonth,
                Amount = 30.75m,
                DueDate = dueDate,
                Status = BillStatus.Paid,
                PaidOn = new DateTimeOffset(dueDate.AddDays(-5).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc))
            };
            dbContext.Bills.Add(paidBill);
            dbContext.BillDays.AddRange(
                new BillDay
                {
                    BillId = paidBill.Id,
                    Date = previousMonth,
                    Reading = 90m,
                    Consumption = 4m,
                    Cost = 12.50m
                },
                new BillDay
                {
                    BillId = paidBill.Id,
                    Date = previousMonth.AddDays(1),
                    Reading = 95m,
                    Consumption = 6m,
                    Cost = 18.25m
                });
        }
    }

    private static async Task EnsureMeterDataAsync(
        ApplicationDbContext dbContext,
        User customer,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (!customer.ZoneId.HasValue)
        {
            throw new InvalidOperationException(
                $"Development end-user '{customer.Email}' must belong to a zone before meter data can be seeded.");
        }

        var meters = await dbContext.Meters
            .Where(item => item.OwnerUserId == customer.Id)
            .OrderBy(item => item.MeterNumber)
            .Take(2)
            .ToListAsync(cancellationToken);
        for (var index = 1; meters.Count < 2; index++)
        {
            var meterNumber = $"DEMO-{customer.Id:N}-{index:00}";
            if (await dbContext.Meters.AnyAsync(
                    item => item.MeterNumber == meterNumber,
                    cancellationToken))
            {
                continue;
            }

            var meter = new Meter
            {
                MeterNumber = meterNumber,
                OwnerUserId = customer.Id,
                ZoneId = customer.ZoneId.Value,
                Status = MeterStatus.Active,
                InstalledDate = now.AddDays(-35),
                TariffCategory = TariffCategory.Residential
            };
            dbContext.Meters.Add(meter);
            meters.Add(meter);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        foreach (var meter in meters)
        {
            if (await dbContext.MeterReadings.AnyAsync(
                    reading => reading.MeterId == meter.Id,
                    cancellationToken))
            {
                continue;
            }

            var today = DateOnly.FromDateTime(now.UtcDateTime);
            var firstDate = today.AddDays(-35);
            var readingValue = 1000m;
            var readings = new List<MeterReading>(36);
            for (var dayOffset = 0; dayOffset <= 35; dayOffset++)
            {
                readingValue += 8m + dayOffset % 5 * 1.5m;
                var date = firstDate.AddDays(dayOffset);
                readings.Add(new MeterReading
                {
                    MeterId = meter.Id,
                    Timestamp = new DateTimeOffset(
                        date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)),
                    Value = readingValue,
                    Source = MeterReadingSource.Automatic
                });
            }

            meter.LastReading = readingValue;
            dbContext.MeterReadings.AddRange(readings);
        }
    }

    private static async Task<User> EnsureUserAsync(
        ApplicationDbContext dbContext,
        string email,
        string name,
        string phone,
        Role role,
        Guid? zoneId,
        bool isActive,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var normalizedEmail = User.NormalizeEmail(email);
        var existing = await dbContext.DomainUsers
            .SingleOrDefaultAsync(user => user.Email == normalizedEmail, cancellationToken);
        if (existing is not null)
        {
            existing.Name = name;
            existing.Phone = phone;
            existing.Role = role;
            existing.ZoneId = zoneId;
            existing.IsActive = isActive;
            existing.DeactivatedAt = isActive ? null : existing.DeactivatedAt ?? now;
            return existing;
        }

        var user = new User
        {
            Name = name,
            Email = normalizedEmail,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString("N")),
            Phone = phone,
            Role = role,
            ZoneId = zoneId,
            IsActive = isActive,
            CreatedAt = now,
            DeactivatedAt = isActive ? null : now
        };
        dbContext.DomainUsers.Add(user);
        return user;
    }
}
