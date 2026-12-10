using System.ComponentModel.DataAnnotations;
using System.Text;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MDMS.API;

internal static class CliCommands
{
    public static bool IsCliCommand(string[] args) =>
        args.Length > 0 && args[0] is "migrate" or "seed-admin";

    public static async Task<int> ExecuteAsync(IServiceProvider services, string[] args)
    {
        if (args.Length == 0)
            return 1;

        return args[0] switch
        {
            "migrate" => await MigrateAsync(services),
            "seed-admin" => await SeedAdminAsync(services, args[1..]),
            _ => 1
        };
    }

    private static async Task<int> MigrateAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await dbContext.Database.MigrateAsync();
        Console.WriteLine("Database migrations applied successfully.");
        return 0;
    }

    private static async Task<int> SeedAdminAsync(IServiceProvider services, string[] args)
    {
        if (!TryParseSeedAdminArgs(args, out var email, out var password, out var name, out var phone, out var parseError))
        {
            Console.Error.WriteLine(parseError);
            PrintSeedAdminUsage();
            return 2;
        }

        var normalizedEmail = User.NormalizeEmail(email);
        if (normalizedEmail.Length is < 3 or > 320 || !new EmailAddressAttribute().IsValid(normalizedEmail))
        {
            Console.Error.WriteLine("Error: A valid email address is required.");
            return 2;
        }

        if (!ValidatePassword(password, out var passwordError))
        {
            Console.Error.WriteLine($"Error: {passwordError}");
            return 2;
        }

        await using var scope = services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await dbContext.Database.MigrateAsync();

        var upperEmail = normalizedEmail.ToUpperInvariant();
        var exists = await dbContext.DomainUsers.AnyAsync(u => u.Email == normalizedEmail)
            || await dbContext.Users.AnyAsync(u => u.NormalizedEmail == upperEmail || u.NormalizedUserName == upperEmail);
        if (exists)
        {
            Console.Error.WriteLine($"Error: An account with email '{normalizedEmail}' already exists.");
            return 1;
        }

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        if (!await roleManager.RoleExistsAsync("EnterpriseAdmin"))
        {
            Console.Error.WriteLine("Error: Required role 'EnterpriseAdmin' was not found. Ensure migrations ran.");
            return 1;
        }

        var now = DateTimeOffset.UtcNow;
        await using var transaction = await dbContext.Database.BeginTransactionAsync();

        var domainUser = new User
        {
            Role = Role.Enterprise,
            ZoneId = null,
            Name = name,
            Email = normalizedEmail,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
            Phone = phone,
            IsActive = true,
            TokenVersion = 1,
            EmailNotificationsEnabled = true,
            SmsNotificationsEnabled = false,
            CreatedAt = now
        };
        dbContext.DomainUsers.Add(domainUser);
        await dbContext.SaveChangesAsync();

        var identityUser = new ApplicationUser
        {
            Id = domainUser.Id,
            UserName = normalizedEmail,
            Email = normalizedEmail,
            PhoneNumber = phone,
            FullName = name,
            ZoneId = null,
            IsActive = true,
            CreatedAtUtc = now,
            LockoutEnabled = true
        };

        var createResult = await userManager.CreateAsync(identityUser, password);
        if (!createResult.Succeeded)
        {
            await transaction.RollbackAsync();
            Console.Error.WriteLine("Error creating Identity account: " +
                string.Join("; ", createResult.Errors.Select(e => e.Description)));
            return 1;
        }

        var roleResult = await userManager.AddToRoleAsync(identityUser, "EnterpriseAdmin");
        if (!roleResult.Succeeded)
        {
            await transaction.RollbackAsync();
            Console.Error.WriteLine("Error assigning EnterpriseAdmin role: " +
                string.Join("; ", roleResult.Errors.Select(e => e.Description)));
            return 1;
        }

        foreach (var type in Enum.GetValues<NotificationType>())
        {
            dbContext.UserNotificationPreferences.Add(new UserNotificationPreference
            {
                UserId = domainUser.Id,
                Type = type,
                IsEnabled = true
            });
        }

        await dbContext.SaveChangesAsync();
        await transaction.CommitAsync();

        Console.WriteLine($"Enterprise Admin account created successfully for {normalizedEmail}.");
        return 0;
    }

    private static bool TryParseSeedAdminArgs(
        string[] args,
        out string email,
        out string password,
        out string name,
        out string phone,
        out string error)
    {
        email = string.Empty;
        password = string.Empty;
        name = "Enterprise Admin";
        phone = "+910000000000";
        error = string.Empty;

        var positional = new List<string>();
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--email" or "-e":
                    if (i + 1 >= args.Length) { error = "Missing value for --email."; return false; }
                    email = args[++i];
                    break;
                case "--password" or "-p":
                    if (i + 1 >= args.Length) { error = "Missing value for --password."; return false; }
                    password = args[++i];
                    break;
                case "--name" or "-n":
                    if (i + 1 >= args.Length) { error = "Missing value for --name."; return false; }
                    name = args[++i].Trim();
                    break;
                case "--phone":
                    if (i + 1 >= args.Length) { error = "Missing value for --phone."; return false; }
                    phone = args[++i].Trim();
                    break;
                default:
                    positional.Add(args[i]);
                    break;
            }
        }

        if (string.IsNullOrWhiteSpace(email) && positional.Count >= 1)
            email = positional[0];
        if (string.IsNullOrEmpty(password) && positional.Count >= 2)
            password = positional[1];

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password))
        {
            error = "Email and password are required.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(name))
            name = "Enterprise Admin";

        return true;
    }

    private static bool ValidatePassword(string password, out string error)
    {
        if (password.Length < 8 || Encoding.UTF8.GetByteCount(password) > 72)
        {
            error = "Password must be at least 8 characters and no more than 72 UTF-8 bytes.";
            return false;
        }

        if (!password.Any(char.IsUpper)
            || !password.Any(char.IsLower)
            || !password.Any(char.IsDigit)
            || password.All(char.IsLetterOrDigit))
        {
            error = "Password must include uppercase, lowercase, digit, and symbol characters.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static void PrintSeedAdminUsage()
    {
        Console.Error.WriteLine(
            "Usage: dotnet run --project backend/MDMS.API -- seed-admin --email <email> --password <password> [--name <fullName>] [--phone <phone>]");
    }
}
