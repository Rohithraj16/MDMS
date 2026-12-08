using MDMS.Application.Accounts;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Identity;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Accounts;

public sealed class AccountService(ApplicationDbContext dbContext) : IAccountService
{
    public async Task<AccountOperationResult> UpdateProfileAsync(
        Guid userId,
        string name,
        string email,
        string phone,
        CancellationToken cancellationToken = default)
    {
        var user = await dbContext.Users.SingleOrDefaultAsync(candidate => candidate.Id == userId, cancellationToken);
        if (user is null)
            return new AccountOperationResult(AccountOperationCode.UserNotFound);
        if (!user.IsActive)
            return new AccountOperationResult(AccountOperationCode.InactiveUser);

        var normalizedEmail = User.NormalizeEmail(email);
        var emailInUse = await dbContext.Users.AnyAsync(
            candidate => candidate.Id != userId && candidate.NormalizedEmail == normalizedEmail.ToUpperInvariant(),
            cancellationToken);
        if (emailInUse)
            return new AccountOperationResult(AccountOperationCode.EmailAlreadyInUse);

        user.FullName = name.Trim();
        user.Email = normalizedEmail;
        user.NormalizedEmail = normalizedEmail.ToUpperInvariant();
        user.UserName = normalizedEmail;
        user.NormalizedUserName = normalizedEmail.ToUpperInvariant();
        user.PhoneNumber = phone.Trim();
        await dbContext.SaveChangesAsync(cancellationToken);
        return new AccountOperationResult(
            AccountOperationCode.Success,
            new ProfileDetails(user.Id, user.FullName, user.Email, user.PhoneNumber));
    }

    public async Task<AccountOperationResult> GetProfileAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var user = await dbContext.Users.AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == userId, cancellationToken);
        if (user is null)
            return new AccountOperationResult(AccountOperationCode.UserNotFound);
        if (!user.IsActive)
            return new AccountOperationResult(AccountOperationCode.InactiveUser);

        return new AccountOperationResult(
            AccountOperationCode.Success,
            new ProfileDetails(user.Id, user.FullName, user.Email ?? string.Empty, user.PhoneNumber ?? string.Empty));
    }
}
