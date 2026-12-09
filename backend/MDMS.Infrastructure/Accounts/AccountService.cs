using MDMS.Application.Access;
using MDMS.Application.Accounts;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Accounts;

public sealed class AccountService(
    ApplicationDbContext dbContext,
    UserManager<ApplicationUser>? userManager = null,
    ICurrentUser? currentUser = null,
    TimeProvider? timeProvider = null) : IAccountService
{
    public async Task<AccountOperationResult> UpdateProfileAsync(
        Guid userId,
        string name,
        string email,
        string phone,
        CancellationToken cancellationToken = default)
    {
        var hasAmbientTransaction = dbContext.Database.CurrentTransaction is not null;
        var transaction = hasAmbientTransaction
            ? null
            : await dbContext.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var user = await dbContext.DomainUsers
                .SingleOrDefaultAsync(candidate => candidate.Id == userId, cancellationToken);
            if (user is null)
                return new AccountOperationResult(AccountOperationCode.UserNotFound);
            if (!user.IsActive)
                return new AccountOperationResult(AccountOperationCode.InactiveUser);

            var normalizedEmail = User.NormalizeEmail(email);
            var normalizedUpperEmail = normalizedEmail.ToUpperInvariant();
            var emailInUse = await dbContext.DomainUsers.AnyAsync(
                candidate => candidate.Id != userId && candidate.Email == normalizedEmail,
                cancellationToken);
            if (!emailInUse)
            {
                emailInUse = await dbContext.Users.AnyAsync(
                    candidate => candidate.Id != userId &&
                        (candidate.NormalizedEmail == normalizedUpperEmail ||
                         candidate.NormalizedUserName == normalizedUpperEmail),
                    cancellationToken);
            }

            if (emailInUse)
                return new AccountOperationResult(AccountOperationCode.EmailAlreadyInUse);

            var trimmedName = name.Trim();
            var trimmedPhone = phone.Trim();
            user.Name = trimmedName;
            user.Email = normalizedEmail;
            user.Phone = trimmedPhone;

            await SyncIdentityUserAsync(userId, trimmedName, normalizedEmail, trimmedPhone, cancellationToken);

            var actorId = currentUser?.UserId ?? user.Id;
            if (await dbContext.DomainUsers.AnyAsync(candidate => candidate.Id == actorId, cancellationToken))
            {
                dbContext.AuditLogs.Add(new AuditLog
                {
                    UserId = actorId,
                    Action = "ProfileUpdated",
                    Resource = $"User:{user.Id};Email:{normalizedEmail}",
                    Status = AuditLogStatus.Success,
                    Timestamp = (timeProvider ?? TimeProvider.System).GetUtcNow()
                });
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
                await transaction.CommitAsync(cancellationToken);

            return new AccountOperationResult(
                AccountOperationCode.Success,
                new ProfileDetails(user.Id, user.Name, user.Email, user.Phone));
        }
        catch
        {
            if (transaction is not null)
                await transaction.RollbackAsync(cancellationToken);
            throw;
        }
        finally
        {
            if (transaction is not null)
                await transaction.DisposeAsync();
        }
    }

    public async Task<AccountOperationResult> GetProfileAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var user = await dbContext.DomainUsers
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == userId, cancellationToken);
        if (user is null)
            return new AccountOperationResult(AccountOperationCode.UserNotFound);
        if (!user.IsActive)
            return new AccountOperationResult(AccountOperationCode.InactiveUser);

        return new AccountOperationResult(
            AccountOperationCode.Success,
            new ProfileDetails(user.Id, user.Name, user.Email, user.Phone));
    }

    private async Task SyncIdentityUserAsync(
        Guid userId,
        string fullName,
        string normalizedEmail,
        string phone,
        CancellationToken cancellationToken)
    {
        if (userManager is not null)
        {
            var identityUser = await userManager.FindByIdAsync(userId.ToString());
            if (identityUser is null)
                return;

            if (!string.Equals(identityUser.Email, normalizedEmail, StringComparison.OrdinalIgnoreCase))
            {
                var setEmailResult = await userManager.SetEmailAsync(identityUser, normalizedEmail);
                if (!setEmailResult.Succeeded)
                    throw new InvalidOperationException(string.Join("; ", setEmailResult.Errors.Select(e => e.Description)));

                var setUserNameResult = await userManager.SetUserNameAsync(identityUser, normalizedEmail);
                if (!setUserNameResult.Succeeded)
                    throw new InvalidOperationException(string.Join("; ", setUserNameResult.Errors.Select(e => e.Description)));
            }

            identityUser.FullName = fullName;
            identityUser.PhoneNumber = phone;
            var updateResult = await userManager.UpdateAsync(identityUser);
            if (!updateResult.Succeeded)
                throw new InvalidOperationException(string.Join("; ", updateResult.Errors.Select(e => e.Description)));
            return;
        }

        var rawIdentity = await dbContext.Users.SingleOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (rawIdentity is null)
            return;

        rawIdentity.FullName = fullName;
        rawIdentity.Email = normalizedEmail;
        rawIdentity.NormalizedEmail = normalizedEmail.ToUpperInvariant();
        rawIdentity.UserName = normalizedEmail;
        rawIdentity.NormalizedUserName = normalizedEmail.ToUpperInvariant();
        rawIdentity.PhoneNumber = phone;
        rawIdentity.SecurityStamp = Guid.NewGuid().ToString();
    }
}
