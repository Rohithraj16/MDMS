using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using MDMS.Application.Access;
using MDMS.Application.Accounts;
using MDMS.Application.Customers;
using MDMS.Application.Meters;
using MDMS.Application.Notifications;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MDMS.Infrastructure.Customers;

public sealed class CustomerService(
    ApplicationDbContext dbContext,
    ICurrentUser currentUser,
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole<Guid>> roleManager,
    IPasswordWorkflowService passwordWorkflowService,
    INotificationEventPublisher notificationPublisher,
    TimeProvider timeProvider,
    ILogger<CustomerService>? logger = null) : ICustomerService
{
    public async Task<CustomerCreateResult> CreateAsync(
        CreateCustomerCommand command,
        CancellationToken cancellationToken = default)
    {
        if (currentUser.UserId is not Guid actorId || currentUser.Role is not (Role.ZoneAdmin or Role.Enterprise))
            return new CustomerCreateResult(CustomerCreateOutcome.Forbidden, ErrorMessage: "Only Zone Admins and Enterprise Admins can create customers.");

        var errors = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        var name = (command.Name ?? string.Empty).Trim();
        var normalizedEmail = User.NormalizeEmail(command.Email ?? string.Empty);
        var phone = (command.Phone ?? string.Empty).Trim();
        var meterNumber = string.IsNullOrWhiteSpace(command.MeterNumber) ? null : command.MeterNumber.Trim();

        if (name.Length is < 1 or > 200)
            errors["name"] = ["Customer name must be between 1 and 200 characters."];
        if (normalizedEmail.Length is < 3 or > 320 || !new EmailAddressAttribute().IsValid(normalizedEmail))
            errors["email"] = ["Enter a valid email address."];
        if (phone.Length is < 6 or > 32)
            errors["phone"] = ["Phone number must be between 6 and 32 characters."];

        Guid? resolvedZoneId;
        if (currentUser.Role == Role.ZoneAdmin)
        {
            if (!currentUser.ZoneId.HasValue)
                return new CustomerCreateResult(CustomerCreateOutcome.Forbidden, ErrorMessage: "Zone Admin does not have an assigned zone.");
            if (command.ZoneId.HasValue && command.ZoneId.Value != currentUser.ZoneId.Value)
            {
                await RecordFailureAuditAsync(actorId, "CustomerCreateDenied", $"RequestedZone:{command.ZoneId.Value}", cancellationToken);
                return new CustomerCreateResult(CustomerCreateOutcome.Forbidden, ErrorMessage: "Zone Admins can only create customers in their own assigned zone.");
            }
            resolvedZoneId = currentUser.ZoneId.Value;
        }
        else
        {
            resolvedZoneId = command.ZoneId;
            if (!resolvedZoneId.HasValue || resolvedZoneId.Value == Guid.Empty)
                errors["zoneId"] = ["Select an active zone for the customer."];
        }

        if (meterNumber is not null && meterNumber.Length is < 3 or > 100)
            errors["meterNumber"] = ["Meter ID must be between 3 and 100 characters."];

        if (errors.Count > 0)
            return new CustomerCreateResult(CustomerCreateOutcome.ValidationError, ErrorMessage: "One or more customer fields are invalid.", FieldErrors: errors);

        var zone = await dbContext.Zones.AsNoTracking()
            .SingleOrDefaultAsync(z => z.Id == resolvedZoneId!.Value, cancellationToken);
        if (zone is null)
            return new CustomerCreateResult(CustomerCreateOutcome.ValidationError, ErrorMessage: "Selected zone does not exist.",
                FieldErrors: new Dictionary<string, string[]> { ["zoneId"] = ["Selected zone does not exist."] });
        if (zone.Status != ZoneStatus.Active)
            return new CustomerCreateResult(CustomerCreateOutcome.ValidationError, ErrorMessage: $"Zone '{zone.Name}' is inactive.",
                FieldErrors: new Dictionary<string, string[]> { ["zoneId"] = [$"Zone '{zone.Name}' is inactive."] });

        var upperEmail = normalizedEmail.ToUpperInvariant();
        if (await dbContext.DomainUsers.AnyAsync(u => u.Email == normalizedEmail, cancellationToken)
            || await dbContext.Users.AnyAsync(u => u.NormalizedEmail == upperEmail || u.NormalizedUserName == upperEmail, cancellationToken))
        {
            return new CustomerCreateResult(
                CustomerCreateOutcome.EmailAlreadyInUse,
                ErrorMessage: "An account with this email address already exists.",
                FieldErrors: new Dictionary<string, string[]> { ["email"] = ["An account with this email address already exists."] });
        }

        if (meterNumber is not null)
        {
            var meterLower = meterNumber.ToLowerInvariant();
            if (await dbContext.Meters.AnyAsync(m => m.MeterNumber.ToLower() == meterLower, cancellationToken))
            {
                return new CustomerCreateResult(
                    CustomerCreateOutcome.MeterNumberConflict,
                    ErrorMessage: $"Meter ID '{meterNumber}' already exists.",
                    FieldErrors: new Dictionary<string, string[]> { ["meterNumber"] = [$"Meter ID '{meterNumber}' already exists."] });
            }
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();

        var domainCustomer = new User
        {
            Role = Role.EndUser,
            ZoneId = zone.Id,
            Name = name,
            Email = normalizedEmail,
            PasswordHash = CreateLegacyPasswordHash(),
            Phone = phone,
            IsActive = true,
            EmailNotificationsEnabled = true,
            SmsNotificationsEnabled = false,
            CreatedAt = now
        };
        dbContext.DomainUsers.Add(domainCustomer);
        await dbContext.SaveChangesAsync(cancellationToken);

        var identityCustomer = new ApplicationUser
        {
            Id = domainCustomer.Id,
            UserName = normalizedEmail,
            Email = normalizedEmail,
            PhoneNumber = phone,
            FullName = name,
            ZoneId = zone.Id,
            CustomerId = domainCustomer.Id,
            IsActive = true,
            CreatedAtUtc = now,
            LockoutEnabled = true
        };

        var createResult = await userManager.CreateAsync(identityCustomer);
        if (!createResult.Succeeded)
        {
            await transaction.RollbackAsync(cancellationToken);
            var hasDup = createResult.Errors.Any(e => e.Code is "DuplicateEmail" or "DuplicateUserName");
            return new CustomerCreateResult(
                hasDup ? CustomerCreateOutcome.EmailAlreadyInUse : CustomerCreateOutcome.ValidationError,
                ErrorMessage: string.Join(" ", createResult.Errors.Select(e => e.Description)));
        }

        if (!await roleManager.RoleExistsAsync("EndUser"))
            throw new InvalidOperationException("The Identity role 'EndUser' has not been seeded.");

        var roleResult = await userManager.AddToRoleAsync(identityCustomer, "EndUser");
        if (!roleResult.Succeeded)
        {
            await transaction.RollbackAsync(cancellationToken);
            return new CustomerCreateResult(
                CustomerCreateOutcome.ValidationError,
                ErrorMessage: string.Join(" ", roleResult.Errors.Select(e => e.Description)));
        }

        foreach (var type in Enum.GetValues<NotificationType>())
        {
            dbContext.UserNotificationPreferences.Add(new UserNotificationPreference
            {
                UserId = domainCustomer.Id,
                Type = type,
                IsEnabled = true
            });
        }

        var createdMeters = new List<MeterListItemDto>();
        if (meterNumber is not null)
        {
            var meter = new Meter
            {
                MeterNumber = meterNumber,
                OwnerUserId = domainCustomer.Id,
                ZoneId = zone.Id,
                Status = MeterStatus.Active,
                LastReading = 0m,
                InstalledDate = now,
                TariffCategory = command.TariffCategory is TariffCategory tc && Enum.IsDefined(tc)
                    ? tc
                    : TariffCategory.Residential
            };
            dbContext.Meters.Add(meter);
            createdMeters.Add(new MeterListItemDto(
                meter.Id, meter.MeterNumber, domainCustomer.Name, zone.Id, zone.Name, meter.Status, meter.LastReading, null));
        }

        dbContext.AuditLogs.Add(new AuditLog
        {
            UserId = actorId,
            Action = "CustomerCreated",
            Resource = $"Customer:{domainCustomer.Email} ({domainCustomer.Id});Zone:{zone.Id}" +
                       (meterNumber is not null ? $";Meter:{meterNumber}" : string.Empty),
            Status = AuditLogStatus.Success,
            Timestamp = now
        });

        await notificationPublisher.PublishAsync(
            domainCustomer.Id,
            NotificationType.System,
            "Welcome to MDMS",
            $"Your customer account in {zone.Name} Zone has been created. Please complete account setup to sign in.",
            cancellationToken);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        try
        {
            await passwordWorkflowService.SendAccountSetupLinkAsync(identityCustomer.Id, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger?.LogWarning(ex, "Customer {CustomerId} created, but account setup email link could not be sent.", domainCustomer.Id);
        }

        return new CustomerCreateResult(
            CustomerCreateOutcome.Success,
            new CustomerDetailsDto(
                domainCustomer.Id,
                domainCustomer.Name,
                domainCustomer.Email,
                domainCustomer.Phone,
                zone.Id,
                zone.Name,
                createdMeters.Count,
                UserStatus.Active,
                createdMeters));
    }

    private async Task RecordFailureAuditAsync(Guid actorId, string action, string resource, CancellationToken cancellationToken)
    {
        dbContext.AuditLogs.Add(new AuditLog
        {
            UserId = actorId,
            Action = action,
            Resource = resource,
            Status = AuditLogStatus.Failure,
            Timestamp = timeProvider.GetUtcNow()
        });
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static string CreateLegacyPasswordHash() =>
        BCrypt.Net.BCrypt.HashPassword(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
}
