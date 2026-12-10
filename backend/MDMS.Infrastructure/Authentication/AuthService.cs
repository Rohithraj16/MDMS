using System.Security.Cryptography;
using System.Text;
using MDMS.Application.Authentication;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace MDMS.Infrastructure.Authentication;

public sealed class AuthService(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    ApplicationDbContext dbContext,
    IJwtTokenService tokenService,
    TimeProvider? clock = null,
    IConfiguration? configuration = null) : IAuthService
{
    private static readonly HashSet<string> SupportedRoles =
        ["EnterpriseAdmin", "ZoneAdmin", "EndUser"];

    public async Task<LoginResult> LoginAsync(
        string email,
        string password,
        string role,
        bool rememberMe = false,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(email)
            || string.IsNullOrEmpty(password)
            || !TryNormalizeRole(role, out var expectedDomainRole, out var expectedIdentityRole))
        {
            return new LoginResult(LoginResultCode.InvalidCredentials);
        }

        var trimmedEmail = email.Trim();
        var normalizedEmail = User.NormalizeEmail(trimmedEmail);
        var domainUser = await dbContext.DomainUsers
            .SingleOrDefaultAsync(candidate => candidate.Email == normalizedEmail, cancellationToken);
        var user = await userManager.FindByEmailAsync(trimmedEmail);

        if (user is null)
        {
            if (domainUser is null)
            {
                return new LoginResult(LoginResultCode.InvalidCredentials);
            }

            return await TryMigrateLegacyUserLoginAsync(
                domainUser,
                password,
                expectedDomainRole,
                expectedIdentityRole,
                rememberMe,
                cancellationToken);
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

        var roles = await userManager.GetRolesAsync(user);
        if (roles.Count != 1 || !SupportedRoles.Contains(roles[0]))
        {
            await WriteLoginAuditAsync(user.Id, success: false, cancellationToken);
            return new LoginResult(LoginResultCode.AccountNotConfigured);
        }

        if (!string.Equals(roles[0], expectedIdentityRole, StringComparison.Ordinal))
        {
            await WriteLoginAuditAsync(user.Id, success: false, cancellationToken);
            return new LoginResult(LoginResultCode.InvalidCredentials);
        }

        if (!user.IsActive || (domainUser is not null && !domainUser.IsActive))
        {
            await WriteLoginAuditAsync(user.Id, success: false, cancellationToken);
            return new LoginResult(LoginResultCode.AccountDeactivated);
        }

        if (expectedIdentityRole == "ZoneAdmin" && !user.ZoneId.HasValue)
        {
            await WriteLoginAuditAsync(user.Id, success: false, cancellationToken);
            return new LoginResult(LoginResultCode.AccountNotConfigured);
        }

        if (domainUser is not null && !IsBcryptHash(domainUser.PasswordHash))
        {
            domainUser.PasswordHash = BCrypt.Net.BCrypt.HashPassword(password);
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        await WriteLoginAuditAsync(user.Id, success: true, cancellationToken);

        var lifetime = ResolveTokenLifetime(rememberMe);
        var issuedToken = tokenService.CreateToken(
            user.Id,
            expectedIdentityRole,
            user.ZoneId,
            lifetime,
            domainUser?.TokenVersion);

        return new LoginResult(
            LoginResultCode.Success,
            new LoginResponse(
                issuedToken.Token,
                issuedToken.ExpiresAtUtc,
                ToClientRole(expectedIdentityRole),
                user.ZoneId,
                user.FullName));
    }

    private async Task<LoginResult> TryMigrateLegacyUserLoginAsync(
        User domainUser,
        string password,
        Role expectedDomainRole,
        string expectedIdentityRole,
        bool rememberMe,
        CancellationToken cancellationToken)
    {
        if (!VerifyLegacyPassword(password, domainUser.PasswordHash, out var needsBcryptUpgrade))
        {
            await WriteLoginAuditAsync(domainUser.Id, success: false, cancellationToken);
            return new LoginResult(LoginResultCode.InvalidCredentials);
        }

        if (domainUser.Role != expectedDomainRole)
        {
            await WriteLoginAuditAsync(domainUser.Id, success: false, cancellationToken);
            return new LoginResult(LoginResultCode.InvalidCredentials);
        }

        if (!domainUser.IsActive)
        {
            await WriteLoginAuditAsync(domainUser.Id, success: false, cancellationToken);
            return new LoginResult(LoginResultCode.AccountDeactivated);
        }

        if (domainUser.Role == Role.ZoneAdmin && !domainUser.ZoneId.HasValue)
        {
            await WriteLoginAuditAsync(domainUser.Id, success: false, cancellationToken);
            return new LoginResult(LoginResultCode.AccountNotConfigured);
        }

        if (needsBcryptUpgrade)
        {
            domainUser.PasswordHash = BCrypt.Net.BCrypt.HashPassword(password);
        }

        var identityUser = new ApplicationUser
        {
            Id = domainUser.Id,
            UserName = domainUser.Email,
            Email = domainUser.Email,
            PhoneNumber = domainUser.Phone,
            FullName = domainUser.Name,
            ZoneId = domainUser.ZoneId,
            IsActive = domainUser.IsActive,
            CreatedAtUtc = domainUser.CreatedAt.ToUniversalTime(),
            DeactivatedAtUtc = domainUser.DeactivatedAt?.ToUniversalTime(),
            LockoutEnabled = true
        };

        var createResult = await userManager.CreateAsync(identityUser);
        if (createResult.Succeeded)
        {
            identityUser.PasswordHash = userManager.PasswordHasher.HashPassword(identityUser, password);
            await userManager.UpdateAsync(identityUser);
            await userManager.AddToRoleAsync(identityUser, expectedIdentityRole);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await WriteLoginAuditAsync(domainUser.Id, success: true, cancellationToken);

        var lifetime = ResolveTokenLifetime(rememberMe);
        var issuedToken = tokenService.CreateToken(
            domainUser.Id,
            expectedIdentityRole,
            domainUser.ZoneId,
            lifetime,
            domainUser.TokenVersion);

        return new LoginResult(
            LoginResultCode.Success,
            new LoginResponse(
                issuedToken.Token,
                issuedToken.ExpiresAtUtc,
                ToClientRole(expectedIdentityRole),
                domainUser.ZoneId,
                domainUser.Name));
    }

    private TimeSpan? ResolveTokenLifetime(bool rememberMe)
    {
        if (!rememberMe)
            return null;

        var days = 7;
        if (int.TryParse(configuration?["Authentication:Jwt:RememberMeDays"], out var configuredDays)
            && configuredDays > 0)
        {
            days = configuredDays;
        }

        return TimeSpan.FromDays(days);
    }

    private static bool TryNormalizeRole(string? rawRole, out Role domainRole, out string identityRole)
    {
        switch (rawRole?.Trim().ToLowerInvariant())
        {
            case "end_user":
            case "enduser":
            case "end-user":
                domainRole = Role.EndUser;
                identityRole = "EndUser";
                return true;
            case "zone_admin":
            case "zoneadmin":
            case "zone-admin":
            case "zone":
                domainRole = Role.ZoneAdmin;
                identityRole = "ZoneAdmin";
                return true;
            case "enterprise_admin":
            case "enterpriseadmin":
            case "enterprise-admin":
            case "enterprise":
                domainRole = Role.Enterprise;
                identityRole = "EnterpriseAdmin";
                return true;
            default:
                domainRole = default;
                identityRole = string.Empty;
                return false;
        }
    }

    private static bool IsBcryptHash(string hash) =>
        !string.IsNullOrEmpty(hash) && hash.StartsWith("$2", StringComparison.Ordinal);

    private static bool VerifyLegacyPassword(string password, string storedHash, out bool needsBcryptUpgrade)
    {
        needsBcryptUpgrade = false;
        if (string.IsNullOrEmpty(storedHash))
            return false;

        if (IsBcryptHash(storedHash))
        {
            return BCrypt.Net.BCrypt.Verify(password, storedHash);
        }

        needsBcryptUpgrade = true;

        // Legacy SHA-256 hex digest (64 hex chars)
        if (storedHash.Length == 64 && storedHash.All(Uri.IsHexDigit))
        {
            var passwordHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(password)));
            return CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(passwordHash),
                Encoding.ASCII.GetBytes(storedHash.ToUpperInvariant()));
        }

        // Legacy plaintext fallback (migrated immediately to BCrypt + Identity on first valid login)
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(password),
            Encoding.UTF8.GetBytes(storedHash));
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
