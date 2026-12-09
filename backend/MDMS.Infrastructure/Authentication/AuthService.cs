using MDMS.Application.Authentication;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Authentication;

public sealed class AuthService(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    ApplicationDbContext dbContext,
    IJwtTokenService tokenService,
    TimeProvider? clock = null) : IAuthService
{
    private static readonly HashSet<string> SupportedRoles =
        ["EnterpriseAdmin", "ZoneAdmin", "EndUser"];

    public async Task<LoginResult> LoginAsync(
        string email,
        string password,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await userManager.FindByEmailAsync(email.Trim());
        if (user is null)
        {
            return new LoginResult(LoginResultCode.InvalidCredentials);
        }

        var signInResult = await signInManager.CheckPasswordSignInAsync(
            user,
            password,
            lockoutOnFailure: true);
        if (!signInResult.Succeeded)
        {
            await WriteLoginAuditAsync(user.Id, success: false, cancellationToken);
            return new LoginResult(LoginResultCode.InvalidCredentials);
        }

        if (!user.IsActive)
        {
            await WriteLoginAuditAsync(user.Id, success: false, cancellationToken);
            return new LoginResult(LoginResultCode.AccountDeactivated);
        }

        var roles = await userManager.GetRolesAsync(user);
        if (roles.Count != 1
            || !SupportedRoles.Contains(roles[0])
            || (roles[0] == "ZoneAdmin" && !user.ZoneId.HasValue))
        {
            await WriteLoginAuditAsync(user.Id, success: false, cancellationToken);
            return new LoginResult(LoginResultCode.AccountNotConfigured);
        }

        await WriteLoginAuditAsync(user.Id, success: true, cancellationToken);
        var role = roles[0];
        var issuedToken = tokenService.CreateToken(user.Id, role, user.ZoneId);
        return new LoginResult(
            LoginResultCode.Success,
            new LoginResponse(
                issuedToken.Token,
                issuedToken.ExpiresAtUtc,
                role,
                user.ZoneId,
                user.FullName));
    }

    public async Task LogLogoutAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        await WriteAuditAsync(userId, "Logout", "Success", AuditLogStatus.Success, cancellationToken);
    }

    private async Task WriteLoginAuditAsync(Guid userId, bool success, CancellationToken cancellationToken) =>
        await WriteAuditAsync(userId, "Login", success ? "Success" : "Failure",
            success ? AuditLogStatus.Success : AuditLogStatus.Failure, cancellationToken);

    private async Task WriteAuditAsync(Guid userId, string action, string result, AuditLogStatus status,
        CancellationToken cancellationToken)
    {
        if (!await dbContext.DomainUsers.AnyAsync(user => user.Id == userId, cancellationToken))
            return;
        dbContext.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            Action = action,
            Resource = $"Authentication:{result}",
            Status = status,
            Timestamp = (clock ?? TimeProvider.System).GetUtcNow()
        });
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<AuthUserDto?> GetCurrentUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is not null)
        {
            if (!user.IsActive)
            {
                return null;
            }

            var roles = await userManager.GetRolesAsync(user);
            if (roles.Count != 1
                || !SupportedRoles.Contains(roles[0])
                || (roles[0] == "ZoneAdmin" && !user.ZoneId.HasValue))
            {
                return null;
            }

            return new AuthUserDto(
                user.Id,
                user.FullName,
                user.Email ?? string.Empty,
                ToClientRole(roles[0]),
                user.ZoneId);
        }

        var legacyUser = await dbContext.DomainUsers
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == userId, cancellationToken);
        if (legacyUser is null || !legacyUser.IsActive)
        {
            return null;
        }

        return new AuthUserDto(
            legacyUser.Id,
            legacyUser.Name,
            legacyUser.Email,
            legacyUser.Role.ToString(),
            legacyUser.ZoneId);
    }

    private static string ToClientRole(string identityRole) =>
        identityRole == "EnterpriseAdmin" ? Role.Enterprise.ToString() : identityRole;
}
