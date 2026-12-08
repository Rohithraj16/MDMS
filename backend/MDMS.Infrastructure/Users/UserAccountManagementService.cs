using System.Security.Cryptography;
using MDMS.Application.Accounts;
using MDMS.Application.Users;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Users;

public sealed class UserAccountManagementService(
    ApplicationDbContext dbContext,
    UserManager<ApplicationUser> userManager,
    IPasswordWorkflowService passwordWorkflowService,
    TimeProvider timeProvider) : IUserAccountManagementService
{
    public async Task<UserAccountManagementResult> CreateAsync(
        CreateUserCommand request,
        Role? actorRole,
        Guid? actorId,
        Guid? actorZoneId,
        string? invitedBy,
        CancellationToken cancellationToken = default)
    {
        if (!TryResolveRole(request.Role, out var role))
            return Failure(UserAccountManagementOutcome.Forbidden, "That role cannot be created through this endpoint.");
        if (!CanManage(actorRole, actorZoneId, role, request.ZoneId))
            return Failure(UserAccountManagementOutcome.Forbidden, "You cannot create this role in the selected zone.");
        if (request.ZoneId == Guid.Empty || string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Email))
            return Failure(UserAccountManagementOutcome.ValidationError, "Name, email, and zone are required.");
        if (!await dbContext.Zones.AnyAsync(zone => zone.Id == request.ZoneId, cancellationToken))
            return Failure(UserAccountManagementOutcome.ZoneNotFound, "The selected zone does not exist.");

        var normalizedEmail = User.NormalizeEmail(request.Email);
        if (await userManager.FindByEmailAsync(normalizedEmail) is not null)
            return Failure(UserAccountManagementOutcome.DuplicateEmail, "An account with this email already exists.");

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();
        var domainUser = new User
        {
            Name = request.Name.Trim(),
            Email = normalizedEmail,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))),
            Phone = string.Empty,
            Role = role,
            ZoneId = request.ZoneId,
            IsActive = true,
            CreatedAt = now
        };
        var identityUser = new ApplicationUser
        {
            Id = domainUser.Id,
            UserName = normalizedEmail,
            Email = normalizedEmail,
            FullName = domainUser.Name,
            ZoneId = request.ZoneId,
            IsActive = true,
            CreatedAtUtc = now,
            LockoutEnabled = true
        };

        dbContext.DomainUsers.Add(domainUser);
        var identityResult = await userManager.CreateAsync(identityUser);
        if (!identityResult.Succeeded)
        {
            await transaction.RollbackAsync(cancellationToken);
            var duplicate = identityResult.Errors.Any(error =>
                error.Code is "DuplicateEmail" or "DuplicateUserName");
            return Failure(
                duplicate ? UserAccountManagementOutcome.DuplicateEmail : UserAccountManagementOutcome.ValidationError,
                duplicate ? "An account with this email already exists." : "The user account could not be created.");
        }

        var addRole = await userManager.AddToRoleAsync(identityUser, GetIdentityRole(role));
        if (!addRole.Succeeded)
        {
            await transaction.RollbackAsync(cancellationToken);
            return Failure(UserAccountManagementOutcome.ValidationError, "The requested role is not configured.");
        }

        var auditUserId = actorId is Guid id
            && await userManager.FindByIdAsync(id.ToString()) is not null
                ? id
                : domainUser.Id;
        dbContext.AuditLogs.Add(new AuditLog
        {
            UserId = auditUserId,
            Action = "User.Created",
            Resource = $"User:{domainUser.Id}",
            Status = AuditLogStatus.Success,
            Timestamp = now
        });
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await passwordWorkflowService.SendAccountSetupLinkAsync(
            identityUser.Id,
            cancellationToken,
            await ResolveInviterNameAsync(invitedBy, actorId, cancellationToken));

        return new UserAccountManagementResult(
            UserAccountManagementOutcome.Success,
            new CreatedUserDto(domainUser.Id, domainUser.Name, domainUser.Email, role, request.ZoneId));
    }

    public async Task<UserAccountManagementResult> ResendInviteAsync(
        Guid userId,
        Role? actorRole,
        Guid? actorId,
        Guid? actorZoneId,
        string? invitedBy,
        CancellationToken cancellationToken = default)
    {
        var identityUser = await userManager.FindByIdAsync(userId.ToString());
        if (identityUser is null || !identityUser.IsActive)
            return Failure(UserAccountManagementOutcome.UserNotFound, "The user account was not found.");
        var roles = await userManager.GetRolesAsync(identityUser);
        if (roles.Count != 1 || !TryResolveRole(roles[0], out var targetRole))
            return Failure(UserAccountManagementOutcome.UserNotFound, "The user account was not found.");
        if (!CanManage(actorRole, actorZoneId, targetRole, identityUser.ZoneId ?? Guid.Empty))
            return Failure(UserAccountManagementOutcome.Forbidden, "You cannot manage this user account.");
        if (await userManager.HasPasswordAsync(identityUser))
            return Failure(UserAccountManagementOutcome.PasswordAlreadySet, "This user has already set a password.");

        await passwordWorkflowService.SendAccountSetupLinkAsync(
            userId,
            cancellationToken,
            await ResolveInviterNameAsync(invitedBy, actorId, cancellationToken));
        return new UserAccountManagementResult(UserAccountManagementOutcome.Success);
    }

    private async Task<string> ResolveInviterNameAsync(
        string? invitedBy,
        Guid? actorId,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(invitedBy))
            return invitedBy.Trim();
        if (actorId is Guid id)
        {
            var identityActor = await userManager.FindByIdAsync(id.ToString());
            if (!string.IsNullOrWhiteSpace(identityActor?.FullName))
                return identityActor.FullName;
            if (!string.IsNullOrWhiteSpace(identityActor?.Email))
                return identityActor.Email;
        }
        return "MDMS administrator";
    }

    private static bool CanManage(Role? actorRole, Guid? actorZoneId, Role targetRole, Guid targetZoneId) =>
        actorRole == Role.Enterprise && targetRole is Role.ZoneAdmin or Role.EndUser
        || actorRole == Role.ZoneAdmin && targetRole == Role.EndUser
            && actorZoneId.HasValue && actorZoneId.Value == targetZoneId;

    private static bool TryResolveRole(string? role, out Role resolved)
    {
        resolved = role switch
        {
            "ZoneAdmin" => Role.ZoneAdmin,
            "EndUser" => Role.EndUser,
            _ => (Role)(-1)
        };
        return Enum.IsDefined(resolved);
    }

    private static string GetIdentityRole(Role role) => role switch
    {
        Role.ZoneAdmin => "ZoneAdmin",
        Role.EndUser => "EndUser",
        _ => throw new ArgumentOutOfRangeException(nameof(role))
    };

    private static UserAccountManagementResult Failure(UserAccountManagementOutcome outcome, string error) =>
        new(outcome, Error: error);
}
