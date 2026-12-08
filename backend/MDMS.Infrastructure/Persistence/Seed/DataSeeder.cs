using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MDMS.Infrastructure.Persistence.Seed;

public static class DataSeeder
{
    private const int RandomSeed = 20261203;
    private static readonly DateOnly LatestBillingMonth = new(2026, 12, 1);

    public static async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();

        if (await dbContext.Zones.AnyAsync(cancellationToken))
        {
            return;
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var random = new Random(RandomSeed);
        var allUsers = new List<User>();
        var enterpriseAdmin = CreateUser(
            random,
            Role.Enterprise,
            null,
            "Enterprise Demo Admin",
            "enterprise.demo@mdms.example.test");
        allUsers.Add(enterpriseAdmin);

        var zoneDefinitions = new (
            string Name,
            string Location,
            string Pincode,
            decimal Latitude,
            decimal Longitude,
            string AdminEmail)[]
        {
            ("Mangalore", "Mangalore, Karnataka", "575001", 12.9141m, 74.8560m, "zone.admin.one@mdms.example.test"),
            ("Udupi", "Udupi, Karnataka", "576101", 13.3409m, 74.7421m, "zone.admin.two@mdms.example.test")
        };

        var zoneAdmins = zoneDefinitions
            .Select((definition, index) => CreateUser(
                random,
                Role.ZoneAdmin,
                null,
                $"Zone Demo Admin {index + 1}",
                definition.AdminEmail))
            .ToList();
        allUsers.AddRange(zoneAdmins);
        dbContext.DomainUsers.AddRange(allUsers);
        await dbContext.SaveChangesAsync(cancellationToken);
        foreach (var user in allUsers)
            await EnsureIdentityUserAsync(userManager, roleManager, user, cancellationToken);

        var zones = zoneDefinitions.Select((definition, index) => new Zone
        {
            Id = NextGuid(random),
            Name = definition.Name,
            Location = definition.Location,
            Pincode = definition.Pincode,
            Latitude = definition.Latitude,
            Longitude = definition.Longitude,
            Description = $"MDMS demo service zone for {definition.Name}.",
            AdminUserId = zoneAdmins[index].Id,
            Status = ZoneStatus.Active
        }).ToList();
        dbContext.Zones.AddRange(zones);
        await dbContext.SaveChangesAsync(cancellationToken);

        var customersByZone = new List<List<User>>();
        for (var zoneIndex = 0; zoneIndex < zones.Count; zoneIndex++)
        {
            var zone = zones[zoneIndex];
            zoneAdmins[zoneIndex].ZoneId = zone.Id;
            await EnsureIdentityUserAsync(userManager, roleManager, zoneAdmins[zoneIndex], cancellationToken);
            var customersForZone = new List<User>();
            for (var customerIndex = 1; customerIndex <= 2; customerIndex++)
            {
                var (email, name, isActive) = (zoneIndex, customerIndex) switch
                {
                    (0, 1) => ("end.user.one@mdms.example.test", "End User One", true),
                    (0, 2) => ("end.user.three@mdms.example.test", "End User Three", true),
                    (1, 1) => ("end.user.two@mdms.example.test", "End User Two", true),
                    _ => ("deactivated.user@mdms.example.test", "Deactivated Demo User", false)
                };
                var customer = CreateUser(
                    random,
                    Role.EndUser,
                    zone.Id,
                    name,
                    email,
                    isActive);
                customersForZone.Add(customer);
                allUsers.Add(customer);
            }

            customersByZone.Add(customersForZone);
        }

        dbContext.DomainUsers.AddRange(allUsers.Where(user => user.Role == Role.EndUser));
        await dbContext.SaveChangesAsync(cancellationToken);
        foreach (var customer in allUsers.Where(user => user.Role == Role.EndUser))
            await EnsureIdentityUserAsync(userManager, roleManager, customer, cancellationToken);

        var customers = customersByZone.SelectMany(zoneCustomers => zoneCustomers).ToList();
        var metersByZone = zones.ToDictionary(zone => zone.Id, _ => new List<Meter>());
        var firstMeterByCustomer = new Dictionary<Guid, Meter>();
        var meterNumber = 1;
        foreach (var zoneCustomers in customersByZone)
        {
            foreach (var customer in zoneCustomers)
            {
                var zoneId = customer.ZoneId!.Value;
                var meterCount = random.Next(1, 4);
                for (var index = 0; index < meterCount; index++)
                {
                    var meter = new Meter
                    {
                        Id = NextGuid(random),
                        MeterNumber = $"MDMS-{meterNumber++:0000}",
                        OwnerUserId = customer.Id,
                        // The owner's zone is the source of truth, keeping every customer's meters in their zone.
                        ZoneId = zoneId,
                        Status = MeterStatus.Active,
                        LastReading = random.Next(100, 5000),
                        InstalledDate = UtcAt(new DateOnly(2023, 1, 1)).AddDays(random.Next(0, 1000)),
                        TariffCategory = (TariffCategory)random.Next(Enum.GetValues<TariffCategory>().Length)
                    };
                    metersByZone[zoneId].Add(meter);
                    firstMeterByCustomer.TryAdd(customer.Id, meter);
                }
            }
        }

        var allMeters = metersByZone.Values.SelectMany(zoneMeters => zoneMeters).ToList();
        dbContext.Meters.AddRange(allMeters);
        await dbContext.SaveChangesAsync(cancellationToken);

        var readings = CreateMeterReadings(random, firstMeterByCustomer[customers[0].Id]);
        dbContext.MeterReadings.AddRange(readings);

        var bills = new List<Bill>();
        var billDays = new List<BillDay>();
        foreach (var customer in customers)
        {
            decimal cumulativeBillDayReading = 0m;
            for (var monthOffset = 11; monthOffset >= 0; monthOffset--)
            {
                var billingMonth = LatestBillingMonth.AddMonths(-monthOffset);
                var dueDate = billingMonth.AddDays(19);
                var status = GetBillStatus(random, 11 - monthOffset);
                var billId = NextGuid(random);
                decimal billDayCosts = 0m;

                if (customer.Id == customers[0].Id)
                {
                    var daysInMonth = DateTime.DaysInMonth(billingMonth.Year, billingMonth.Month);
                    for (var dayNumber = 1; dayNumber <= daysInMonth; dayNumber++)
                    {
                        var consumption = random.Next(3, 21);
                        cumulativeBillDayReading += consumption;
                        var rate = random.Next(50, 401) / 100m;
                        var cost = decimal.Round(consumption * rate, 2);
                        billDayCosts += cost;
                        billDays.Add(new BillDay
                        {
                            Id = NextGuid(random),
                            BillId = billId,
                            Date = billingMonth.AddDays(dayNumber - 1),
                            Reading = cumulativeBillDayReading,
                            Consumption = consumption,
                            Cost = cost
                        });
                    }
                }

                bills.Add(new Bill
                {
                    Id = billId,
                    CustomerId = customer.Id,
                    BillingMonth = billingMonth,
                    Amount = customer.Id == customers[0].Id
                        ? decimal.Round(billDayCosts, 2)
                        : random.Next(2500, 15001) / 100m,
                    DueDate = dueDate,
                    Status = status,
                    PaidOn = status == BillStatus.Paid ? UtcAt(dueDate.AddDays(-5)) : null
                });
            }
        }

        dbContext.Bills.AddRange(bills);
        dbContext.BillDays.AddRange(billDays);

        var alerts = CreateAlerts(random, zones, metersByZone);
        dbContext.Alerts.AddRange(alerts);

        var notifications = CreateNotifications(random, customersByZone, zoneAdmins, enterpriseAdmin);
        dbContext.Notifications.AddRange(notifications);

        var auditLogs = CreateAuditLogs(random, allUsers, zones);
        dbContext.AuditLogs.AddRange(auditLogs);

        var zoneSettings = zones.SelectMany(zone => new[]
        {
            NewSetting(random, zone.Id, "HighConsumptionThreshold", "100"),
            NewSetting(random, zone.Id, "AlertNotificationsEnabled", "true"),
            NewSetting(random, zone.Id, "DefaultTariffCategory", nameof(TariffCategory.Residential))
        }).ToList();
        dbContext.ZoneSettings.AddRange(zoneSettings);

        dbContext.EnterpriseSettings.AddRange(new[]
        {
            NewEnterpriseSetting(random, "OrganizationName", "MDMS Demo Enterprise"),
            NewEnterpriseSetting(random, "BillingCurrency", "INR"),
            NewEnterpriseSetting(random, "SupportEmail", "support@mdms.example.test")
        });

        var preferences = allUsers.SelectMany(user => Enum.GetValues<NotificationType>().Select(type => new UserNotificationPreference
        {
            Id = NextGuid(random),
            UserId = user.Id,
            Type = type,
            IsEnabled = true
        })).ToList();
        dbContext.UserNotificationPreferences.AddRange(preferences);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static async Task EnsureIdentityUserAsync(
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole<Guid>> roleManager,
        User legacyUser,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var role = legacyUser.Role == Role.Enterprise ? "EnterpriseAdmin" : legacyUser.Role.ToString();
        if (!await roleManager.RoleExistsAsync(role))
            throw new InvalidOperationException($"The Identity role '{role}' is not configured.");

        var identityUser = await userManager.FindByIdAsync(legacyUser.Id.ToString());
        if (identityUser is null)
        {
            identityUser = new ApplicationUser
            {
                Id = legacyUser.Id,
                UserName = legacyUser.Email,
                Email = legacyUser.Email,
                PhoneNumber = legacyUser.Phone,
                FullName = legacyUser.Name,
                ZoneId = legacyUser.ZoneId,
                IsActive = legacyUser.IsActive,
                CreatedAtUtc = legacyUser.CreatedAt.ToUniversalTime(),
                DeactivatedAtUtc = legacyUser.DeactivatedAt?.ToUniversalTime(),
                LockoutEnabled = true
            };
            var result = await userManager.CreateAsync(identityUser);
            if (!result.Succeeded)
                throw new InvalidOperationException($"Could not create the development identity user: {string.Join(", ", result.Errors.Select(error => error.Code))}");
        }

        var roles = await userManager.GetRolesAsync(identityUser);
        if (!roles.Contains(role, StringComparer.Ordinal))
        {
            var result = await userManager.AddToRoleAsync(identityUser, role);
            if (!result.Succeeded)
                throw new InvalidOperationException($"Could not assign the development identity role: {string.Join(", ", result.Errors.Select(error => error.Code))}");
        }
    }

    private static User CreateUser(
        Random random,
        Role role,
        Guid? zoneId,
        string name,
        string email,
        bool isActive = true) => new()
    {
        Id = NextGuid(random),
        Role = role,
        ZoneId = zoneId,
        Name = name,
        Email = email,
        PasswordHash = BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString()),
        Phone = $"+91{random.Next(600000000, 999999999)}",
        IsActive = isActive,
        CreatedAt = DateTimeOffset.UtcNow,
        DeactivatedAt = isActive ? null : DateTimeOffset.UtcNow
    };

    private static BillStatus GetBillStatus(Random random, int monthIndex)
    {
        if (monthIndex == 11)
        {
            return BillStatus.Pending;
        }

        return monthIndex switch
        {
            0 => BillStatus.Paid,
            1 => BillStatus.Overdue,
            2 => BillStatus.Pending,
            _ => (BillStatus)random.Next(Enum.GetValues<BillStatus>().Length)
        };
    }

    private static List<MeterReading> CreateMeterReadings(Random random, Meter meter)
    {
        var readings = new List<MeterReading>();
        var firstDay = new DateOnly(2026, 1, 1);
        var dailyReading = random.Next(1000, 5000);

        for (var dayOffset = 0; dayOffset < 365; dayOffset++)
        {
            var date = firstDay.AddDays(dayOffset);
            var previousReading = dailyReading;
            var dailyConsumption = random.Next(8, 31);
            dailyReading += dailyConsumption;

            if (dayOffset == 0)
            {
                for (var hour = 0; hour < 24; hour++)
                {
                    var hourlyValue = previousReading + decimal.Round(dailyConsumption * (hour + 1) / 24m, 3);
                    readings.Add(new MeterReading
                    {
                        Id = NextGuid(random),
                        MeterId = meter.Id,
                        Value = hourlyValue,
                        Timestamp = UtcAt(date, hour),
                        Source = MeterReadingSource.Automatic
                    });
                }
            }

            readings.Add(new MeterReading
            {
                Id = NextGuid(random),
                MeterId = meter.Id,
                Value = dailyReading,
                Timestamp = UtcAt(date, 23, 59),
                Source = MeterReadingSource.Automatic
            });
        }

        meter.LastReading = dailyReading;
        return readings;
    }

    private static List<Alert> CreateAlerts(Random random, IReadOnlyList<Zone> zones, IReadOnlyDictionary<Guid, List<Meter>> metersByZone)
    {
        var alerts = new List<Alert>();
        for (var zoneIndex = 0; zoneIndex < zones.Count; zoneIndex++)
        {
            var zone = zones[zoneIndex];
            var zoneMeters = metersByZone[zone.Id];
            for (var index = 0; index < 7; index++)
            {
                alerts.Add(new Alert
                {
                    Id = NextGuid(random),
                    ZoneId = zone.Id,
                    MeterId = zoneMeters[random.Next(zoneMeters.Count)].Id,
                    Severity = (AlertSeverity)((zoneIndex + index) % Enum.GetValues<AlertSeverity>().Length),
                    Type = (AlertType)((zoneIndex + index) % Enum.GetValues<AlertType>().Length),
                    Status = (AlertStatus)((zoneIndex + index) % Enum.GetValues<AlertStatus>().Length),
                    CreatedAt = UtcAt(LatestBillingMonth, 9).AddDays(-random.Next(0, 45))
                });
            }
        }

        return alerts;
    }

    private static List<Notification> CreateNotifications(Random random, IReadOnlyList<List<User>> customersByZone, IReadOnlyList<User> zoneAdmins, User enterpriseAdmin)
    {
        var notifications = new List<Notification>();
        for (var zoneIndex = 0; zoneIndex < customersByZone.Count; zoneIndex++)
        {
            var recipients = customersByZone[zoneIndex].Take(4).Append(zoneAdmins[zoneIndex]);
            foreach (var user in recipients)
            {
                notifications.Add(new Notification
                {
                    Id = NextGuid(random),
                    UserId = user.Id,
                    Type = (NotificationType)random.Next(Enum.GetValues<NotificationType>().Length),
                    Message = $"Demo notification for {user.Name}.",
                    IsRead = random.Next(2) == 0,
                    CreatedAt = UtcAt(LatestBillingMonth.AddDays(2), 12).AddDays(-random.Next(0, 30))
                });
            }
        }

        notifications.Add(new Notification
        {
            Id = NextGuid(random),
            UserId = enterpriseAdmin.Id,
            Type = NotificationType.System,
            Message = "MDMS demo data has been initialized.",
            IsRead = false,
            CreatedAt = UtcAt(LatestBillingMonth.AddDays(2), 12)
        });
        return notifications;
    }

    private static List<AuditLog> CreateAuditLogs(Random random, IReadOnlyList<User> users, IReadOnlyList<Zone> zones)
    {
        var actions = new[] { "Created", "Updated", "Viewed", "Acknowledged" };
        var resources = new[] { "User", "Zone", "Meter", "Bill", "Alert" };
        return Enumerable.Range(0, 40).Select(index => new AuditLog
        {
            Id = NextGuid(random),
            UserId = users[random.Next(users.Count)].Id,
            Action = actions[random.Next(actions.Length)],
            Resource = $"{resources[random.Next(resources.Length)]}:{zones[index % zones.Count].Name}",
            Status = index % 5 == 0 ? AuditLogStatus.Failure : AuditLogStatus.Success,
            Timestamp = UtcAt(LatestBillingMonth.AddDays(2), 15).AddDays(-random.Next(0, 180))
        }).ToList();
    }

    private static ZoneSettings NewSetting(Random random, Guid zoneId, string key, string value) => new()
    {
        Id = NextGuid(random),
        ZoneId = zoneId,
        Key = key,
        Value = value
    };

    private static EnterpriseSettings NewEnterpriseSetting(Random random, string key, string value) => new()
    {
        Id = NextGuid(random),
        Key = key,
        Value = value
    };

    private static Guid NextGuid(Random random)
    {
        var bytes = new byte[16];
        random.NextBytes(bytes);
        return new Guid(bytes);
    }

    private static DateTimeOffset UtcAt(DateOnly date, int hour = 0, int minute = 0) =>
        new(date.ToDateTime(new TimeOnly(hour, minute), DateTimeKind.Utc));
}
