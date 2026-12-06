using MDMS.Application.Accounts;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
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
        var user = await dbContext.DomainUsers
            .SingleOrDefaultAsync(candidate => candidate.Id == userId, cancellationToken);
        if (user is null)
            return new AccountOperationResult(AccountOperationCode.UserNotFound);
        if (!user.IsActive)
            return new AccountOperationResult(AccountOperationCode.InactiveUser);

        var normalizedEmail = User.NormalizeEmail(email);
        var emailInUse = await dbContext.DomainUsers.AnyAsync(
            candidate => candidate.Id != userId && candidate.Email == normalizedEmail,
            cancellationToken);
        if (emailInUse)
            return new AccountOperationResult(AccountOperationCode.EmailAlreadyInUse);

        user.Name = name.Trim();
        user.Email = normalizedEmail;
        user.Phone = phone.Trim();
        await dbContext.SaveChangesAsync(cancellationToken);
        return new AccountOperationResult(
            AccountOperationCode.Success,
            new ProfileDetails(user.Id, user.Name, user.Email, user.Phone));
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
}
