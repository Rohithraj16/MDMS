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
    IJwtTokenService tokenService) : IAuthService
{
    private static readonly HashSet<string> SupportedRoles =
        ["EnterpriseAdmin", "ZoneAdmin", "EndUser"];

    public async Task<LoginResult> LoginAsync(
        string email,
        string password,
        string? selectedRole = null,
        bool rememberMe = false,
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
            return new LoginResult(LoginResultCode.InvalidCredentials);
        }

        if (!user.IsActive)
        {
            return new LoginResult(LoginResultCode.AccountDeactivated);
        }

        var roles = await userManager.GetRolesAsync(user);
        if (roles.Count != 1
            || !SupportedRoles.Contains(roles[0])
            || (roles[0] == "ZoneAdmin" && !user.ZoneId.HasValue)
            || (selectedRole is not null && !string.Equals(
                roles[0], NormalizeSelectedRole(selectedRole), StringComparison.Ordinal)))
        {
            return selectedRole is not null
                ? new LoginResult(LoginResultCode.InvalidCredentials)
                : new LoginResult(LoginResultCode.AccountNotConfigured);
        }

        var role = roles[0];
        var issuedToken = tokenService.CreateToken(
            user.Id,
            role,
            user.ZoneId,
            rememberMe ? TimeSpan.FromDays(30) : null,
            user.SecurityStamp);
        return new LoginResult(
            LoginResultCode.Success,
            new LoginResponse(
                issuedToken.Token,
                issuedToken.ExpiresAtUtc,
                role,
                user.ZoneId,
                user.FullName));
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

    private static string NormalizeSelectedRole(string role) => role switch
    {
        "Enterprise" or "EnterpriseAdmin" => "EnterpriseAdmin",
        "ZoneAdmin" => "ZoneAdmin",
        "EndUser" => "EndUser",
        _ => string.Empty
    };
}
