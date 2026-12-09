using System.ComponentModel.DataAnnotations;
using MDMS.Application.Access;
using MDMS.Application.Users;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Users;

public sealed class AdminUserService(
    ApplicationDbContext dbContext,
    ICurrentUser currentUser,
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole<Guid>> roleManager,
    TimeProvider timeProvider) : IAdminUserService
{
    public async Task<AdminCreateResult> CreateAdminAsync(
        CreateAdminCommand command,
        CancellationToken cancellationToken = default)
    {
        if (currentUser.UserId is not Guid actorId || currentUser.Role != Role.Enterprise)
        {
            return new AdminCreateResult(
                AdminCreateOutcome.Forbidden,
                ErrorMessage: "Only Enterprise Admins can create admin accounts.");
        }

        var errors = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        var name = (command.Name ?? string.Empty).Trim();
        var normalizedEmail = User.NormalizeEmail(command.Email ?? string.Empty);
        var phone = (command.Phone ?? string.Empty).Trim();
        var password = command.Password ?? string.Empty;

        if (name.Length is < 1 or > 200)
            errors["name"] = ["Full name must be between 1 and 200 characters."];
        if (normalizedEmail.Length is < 3 or > 320 || !new EmailAddressAttribute().IsValid(normalizedEmail))
            errors["email"] = ["Enter a valid email address."];
        if (phone.Length is < 6 or > 32)
            errors["phone"] = ["Phone number must be between 6 and 32 characters."];
        if (string.IsNullOrWhiteSpace(password))
            errors["password"] = ["Password is required."];

        if (command.Role is not (Role.Enterprise or Role.ZoneAdmin))
            errors["role"] = ["Role must be Enterprise or ZoneAdmin."];

        Zone? assignedZone = null;
        if (command.Role == Role.ZoneAdmin)
        {
            if (command.ZoneId.HasValue && command.ZoneId.Value != Guid.Empty)
            {
                assignedZone = await dbContext.Zones
                    .SingleOrDefaultAsync(z => z.Id == command.ZoneId.Value, cancellationToken);
                if (assignedZone is null)
                {
                    return new AdminCreateResult(
                        AdminCreateOutcome.ZoneNotFound,
                        ErrorMessage: "Selected zone does not exist.",
                        FieldErrors: new Dictionary<string, string[]> { ["zoneId"] = ["Selected zone does not exist."] });
                }

                if (assignedZone.Status != ZoneStatus.Active)
                {
                    errors["zoneId"] = [$"Zone '{assignedZone.Name}' is inactive and cannot be assigned an admin."];
                }
                else if (assignedZone.AdminUserId.HasValue)
                {
                    errors["zoneId"] = [$"Zone '{assignedZone.Name}' already has an assigned Zone Admin."];
                }
            }
        }
        else if (command.ZoneId.HasValue && command.ZoneId.Value != Guid.Empty)
        {
            errors["zoneId"] = ["Enterprise Admins are organization-wide and cannot be scoped to a single zone."];
        }

        if (errors.Count > 0)
        {
            return new AdminCreateResult(
                AdminCreateOutcome.ValidationError,
                ErrorMessage: "One or more admin account fields are invalid.",
                FieldErrors: errors);
        }

        var upperEmail = normalizedEmail.ToUpperInvariant();
        if (await dbContext.DomainUsers.AnyAsync(u => u.Email == normalizedEmail, cancellationToken)
            || await dbContext.Users.AnyAsync(
                u => u.NormalizedEmail == upperEmail || u.NormalizedUserName == upperEmail,
                cancellationToken))
        {
            return new AdminCreateResult(
                AdminCreateOutcome.EmailAlreadyInUse,
                ErrorMessage: "An account with this email address already exists.",
                FieldErrors: new Dictionary<string, string[]> { ["email"] = ["An account with this email address already exists."] });
        }

        var identityRole = command.Role == Role.Enterprise ? "EnterpriseAdmin" : nameof(Role.ZoneAdmin);
        if (!await roleManager.RoleExistsAsync(identityRole))
            throw new InvalidOperationException($"The Identity role '{identityRole}' has not been seeded.");

        var now = timeProvider.GetUtcNow();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var domainUser = new User
        {
            Role = command.Role,
            ZoneId = assignedZone?.Id,
            Name = name,
            Email = normalizedEmail,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
            Phone = phone,
            IsActive = true,
            EmailNotificationsEnabled = true,
            SmsNotificationsEnabled = false,
            CreatedAt = now
        };
        dbContext.DomainUsers.Add(domainUser);
        await dbContext.SaveChangesAsync(cancellationToken);

        var identityUser = new ApplicationUser
        {
            Id = domainUser.Id,
            UserName = normalizedEmail,
            Email = normalizedEmail,
            PhoneNumber = phone,
            FullName = name,
            ZoneId = assignedZone?.Id,
            IsActive = true,
            CreatedAtUtc = now,
            LockoutEnabled = true
        };

        var createResult = await userManager.CreateAsync(identityUser, password);
        if (!createResult.Succeeded)
        {
            await transaction.RollbackAsync(cancellationToken);
            var hasDup = createResult.Errors.Any(e => e.Code is "DuplicateEmail" or "DuplicateUserName");
            var errMessages = createResult.Errors.Select(e => e.Description).ToArray();
            return new AdminCreateResult(
                hasDup ? AdminCreateOutcome.EmailAlreadyInUse : AdminCreateOutcome.ValidationError,
                ErrorMessage: string.Join(" ", errMessages),
                FieldErrors: hasDup
                    ? new Dictionary<string, string[]> { ["email"] = errMessages }
                    : new Dictionary<string, string[]> { ["password"] = errMessages });
        }

        var roleResult = await userManager.AddToRoleAsync(identityUser, identityRole);
        if (!roleResult.Succeeded)
        {
            await transaction.RollbackAsync(cancellationToken);
            return new AdminCreateResult(
                AdminCreateOutcome.ValidationError,
                ErrorMessage: string.Join(" ", roleResult.Errors.Select(e => e.Description)));
        }

        if (assignedZone is not null)
        {
            assignedZone.AdminUserId = domainUser.Id;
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

        dbContext.AuditLogs.Add(new AuditLog
        {
            UserId = actorId,
            Action = command.Role == Role.Enterprise ? "EnterpriseAdminCreated" : "ZoneAdminCreated",
            Resource = assignedZone is not null
                ? $"User:{domainUser.Id};Zone:{assignedZone.Id}"
                : $"User:{domainUser.Id}",
            Status = AuditLogStatus.Success,
            Timestamp = now
        });

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var dto = new UserListItemDto(
            domainUser.Id,
            domainUser.Name,
            domainUser.Email,
            domainUser.Role,
            assignedZone?.Name,
            UserStatus.Active);

        return new AdminCreateResult(AdminCreateOutcome.Success, dto);
    }
}
