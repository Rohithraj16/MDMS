using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Text;
using MDMS.API.Security;
using MDMS.Application.Authentication;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Authentication;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MDMS.Tests;

public sealed class AuthServiceTests
{
    private const string ValidPassword = "CorrectPassword123!";

    [Fact]
    public async Task Login_SucceedsForAllThreeRolesWithCorrectClaims()
    {
        await using var fixture = await AuthFixture.CreateAsync();

        var enterpriseDomain = new User
        {
            Name = "Enterprise Admin",
            Email = "enterprise@example.test",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(ValidPassword),
            Phone = "+910000000001",
            Role = Role.Enterprise
        };
        var zoneAdminDomain = new User
        {
            Name = "Zone Admin",
            Email = "zone.admin@example.test",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(ValidPassword),
            Phone = "+910000000002",
            Role = Role.ZoneAdmin
        };
        fixture.DbContext.DomainUsers.AddRange(enterpriseDomain, zoneAdminDomain);
        await fixture.DbContext.SaveChangesAsync();

        var zone = new Zone
        {
            Name = "Test zone",
            Location = "Test location",
            Pincode = "575001",
            AdminUserId = zoneAdminDomain.Id
        };
        fixture.DbContext.Zones.Add(zone);
        await fixture.DbContext.SaveChangesAsync();
        zoneAdminDomain.ZoneId = zone.Id;

        var endUserDomain = new User
        {
            Name = "End User",
            Email = "end.user@example.test",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(ValidPassword),
            Phone = "+910000000003",
            Role = Role.EndUser,
            ZoneId = zone.Id
        };
        fixture.DbContext.DomainUsers.Add(endUserDomain);
        await fixture.DbContext.SaveChangesAsync();

        await fixture.CreateIdentityUserAsync(enterpriseDomain, "EnterpriseAdmin");
        await fixture.CreateIdentityUserAsync(zoneAdminDomain, "ZoneAdmin");
        await fixture.CreateIdentityUserAsync(endUserDomain, "EndUser");

        var endUserResult = await fixture.AuthService.LoginAsync("end.user@example.test", ValidPassword, "end_user");
        var zoneResult = await fixture.AuthService.LoginAsync(" ZONE.ADMIN@example.test ", ValidPassword, "zone_admin");
        var enterpriseResult = await fixture.AuthService.LoginAsync("enterprise@example.test", ValidPassword, "enterprise_admin");

        Assert.Equal(LoginResultCode.Success, endUserResult.Code);
        Assert.Equal("EndUser", endUserResult.Response!.Role);

        Assert.Equal(LoginResultCode.Success, zoneResult.Code);
        Assert.Equal("ZoneAdmin", zoneResult.Response!.Role);
        Assert.Equal(zone.Id, zoneResult.Response.ZoneId);
        Assert.Equal("Zone Admin", zoneResult.Response.DisplayName);
        Assert.Equal(TimeSpan.Zero, zoneResult.Response.ExpiresAtUtc.Offset);

        var zoneToken = new JwtSecurityTokenHandler().ReadJwtToken(zoneResult.Response.Token);
        Assert.Equal(zoneAdminDomain.Id.ToString(), zoneToken.Claims.Single(claim => claim.Type == "sub").Value);
        Assert.Equal("ZoneAdmin", zoneToken.Claims.Single(claim => claim.Type == "role").Value);
        Assert.Equal(zone.Id.ToString(), zoneToken.Claims.Single(claim => claim.Type == "zone_id").Value);
        Assert.Equal("1", zoneToken.Claims.Single(claim => claim.Type == "ver").Value);
        Assert.DoesNotContain(zoneToken.Claims, claim =>
            claim.Type is "email" or "phone" or "name" or "PhoneNumber");

        Assert.Equal(LoginResultCode.Success, enterpriseResult.Code);
        Assert.Equal("Enterprise", enterpriseResult.Response!.Role);
        var entToken = new JwtSecurityTokenHandler().ReadJwtToken(enterpriseResult.Response.Token);
        Assert.Equal("EnterpriseAdmin", entToken.Claims.Single(claim => claim.Type == "role").Value);
    }

    [Fact]
    public async Task Login_RejectsWrongRoleWithSameGenericFailure()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var user = await fixture.CreateIdentityUserAsync(
            "user@example.test",
            "Test User",
            "EndUser");

        var wrongRole = await fixture.AuthService.LoginAsync(user.Email!, ValidPassword, "enterprise_admin");
        var wrongZoneRole = await fixture.AuthService.LoginAsync(user.Email!, ValidPassword, "zone_admin");
        var wrongPassword = await fixture.AuthService.LoginAsync(user.Email!, "wrong", "end_user");

        Assert.Equal(LoginResultCode.InvalidCredentials, wrongRole.Code);
        Assert.Equal(LoginResultCode.InvalidCredentials, wrongZoneRole.Code);
        Assert.Equal(LoginResultCode.InvalidCredentials, wrongPassword.Code);
    }

    [Fact]
    public async Task Login_RememberMeExtendsTokenLifetime()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var user = await fixture.CreateIdentityUserAsync("remember@example.test", "Remember User", "EndUser");

        var standard = await fixture.AuthService.LoginAsync(user.Email!, ValidPassword, "end_user", rememberMe: false);
        var extended = await fixture.AuthService.LoginAsync(user.Email!, ValidPassword, "end_user", rememberMe: true);

        Assert.Equal(LoginResultCode.Success, standard.Code);
        Assert.Equal(LoginResultCode.Success, extended.Code);
        Assert.True(extended.Response!.ExpiresAtUtc - standard.Response!.ExpiresAtUtc > TimeSpan.FromDays(6));
    }

    [Fact]
    public async Task Login_MigratesLegacyWeakPasswordUserToBcryptAndIdentity()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var legacySha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ValidPassword))).ToLowerInvariant();
        var domainUser = new User
        {
            Name = "Legacy User",
            Email = "legacy@example.test",
            PasswordHash = legacySha256,
            Phone = "+910000000099",
            Role = Role.EndUser,
            IsActive = true
        };
        fixture.DbContext.DomainUsers.Add(domainUser);
        await fixture.DbContext.SaveChangesAsync();

        var wrongRole = await fixture.AuthService.LoginAsync("legacy@example.test", ValidPassword, "zone_admin");
        Assert.Equal(LoginResultCode.InvalidCredentials, wrongRole.Code);

        var success = await fixture.AuthService.LoginAsync("legacy@example.test", ValidPassword, "end_user");
        Assert.Equal(LoginResultCode.Success, success.Code);

        var refreshedDomain = await fixture.DbContext.DomainUsers.SingleAsync(u => u.Id == domainUser.Id);
        Assert.StartsWith("$2", refreshedDomain.PasswordHash);
        var identityUser = await fixture.UserManager.FindByEmailAsync("legacy@example.test");
        Assert.NotNull(identityUser);
        Assert.True(await fixture.UserManager.CheckPasswordAsync(identityUser, ValidPassword));
    }

    [Fact]
    public async Task Login_ReturnsSameFailureForUnknownEmailAndWrongPasswordAndLocksRepeatedFailures()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var user = await fixture.CreateIdentityUserAsync(
            "user@example.test",
            "Test User",
            "EndUser");

        var unknown = await fixture.AuthService.LoginAsync("missing@example.test", "wrong", "end_user");
        var firstFailure = await fixture.AuthService.LoginAsync(user.Email!, "wrong", "end_user");
        var secondFailure = await fixture.AuthService.LoginAsync(user.Email!, "wrong", "end_user");
        var thirdFailure = await fixture.AuthService.LoginAsync(user.Email!, "wrong", "end_user");

        Assert.Equal(LoginResultCode.InvalidCredentials, unknown.Code);
        Assert.Equal(LoginResultCode.InvalidCredentials, firstFailure.Code);
        Assert.Equal(LoginResultCode.InvalidCredentials, secondFailure.Code);
        Assert.Equal(LoginResultCode.InvalidCredentials, thirdFailure.Code);
        Assert.True(await fixture.UserManager.IsLockedOutAsync(user));
        Assert.Equal(
            LoginResultCode.InvalidCredentials,
            (await fixture.AuthService.LoginAsync(user.Email!, ValidPassword, "end_user")).Code);
    }

    [Fact]
    public async Task Login_ReturnsDeactivatedOnlyAfterCredentialsAndRoleAreValid()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var user = await fixture.CreateIdentityUserAsync(
            "inactive@example.test",
            "Inactive User",
            "EndUser",
            isActive: false);

        var wrongPassword = await fixture.AuthService.LoginAsync(user.Email!, "wrong", "end_user");
        var wrongRole = await fixture.AuthService.LoginAsync(user.Email!, ValidPassword, "zone_admin");
        var correctPassword = await fixture.AuthService.LoginAsync(user.Email!, ValidPassword, "end_user");

        Assert.Equal(LoginResultCode.InvalidCredentials, wrongPassword.Code);
        Assert.Equal(LoginResultCode.InvalidCredentials, wrongRole.Code);
        Assert.Equal(LoginResultCode.AccountDeactivated, correctPassword.Code);
    }

    private sealed class AuthFixture : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;
        private readonly ServiceProvider _serviceProvider;
        private readonly AsyncServiceScope _scope;

        private AuthFixture(SqliteConnection connection, ServiceProvider serviceProvider, AsyncServiceScope scope)
        {
            _connection = connection;
            _serviceProvider = serviceProvider;
            _scope = scope;
            DbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            UserManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            AuthService = scope.ServiceProvider.GetRequiredService<IAuthService>();
        }

        public ApplicationDbContext DbContext { get; }
        public UserManager<ApplicationUser> UserManager { get; }
        public IAuthService AuthService { get; }

        public static async Task<AuthFixture> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var settings = new JwtSettings
            {
                Key = "test-signing-key-with-at-least-thirty-two-characters",
                Issuer = "mdms-tests",
                Audience = "mdms-test-client",
                AccessTokenMinutes = 30,
                RememberMeDays = 7
            };
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Authentication:Jwt:RememberMeDays"] = "7"
                })
                .Build();
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddHttpContextAccessor();
            services.AddAuthentication();
            services.AddSingleton<IConfiguration>(config);
            services.AddDbContext<ApplicationDbContext>(options => options.UseSqlite(connection));
            services.AddIdentityCore<ApplicationUser>(options =>
                {
                    options.Password.RequiredLength = 8;
                    options.Password.RequireUppercase = true;
                    options.Password.RequireLowercase = true;
                    options.Password.RequireDigit = true;
                    options.Password.RequireNonAlphanumeric = true;
                    options.User.RequireUniqueEmail = true;
                    options.Lockout.AllowedForNewUsers = true;
                    options.Lockout.MaxFailedAccessAttempts = 3;
                    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                })
                .AddRoles<IdentityRole<Guid>>()
                .AddEntityFrameworkStores<ApplicationDbContext>()
                .AddSignInManager();
            services.AddSingleton(settings);
            services.AddSingleton<TimeProvider>(TimeProvider.System);
            services.AddSingleton<IJwtTokenService, JwtTokenService>();
            services.AddScoped<IAuthService, AuthService>();

            var serviceProvider = services.BuildServiceProvider();
            var scope = serviceProvider.CreateAsyncScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await dbContext.Database.EnsureCreatedAsync();
            return new AuthFixture(connection, serviceProvider, scope);
        }

        public async Task<ApplicationUser> CreateIdentityUserAsync(
            string email,
            string fullName,
            string role,
            Guid? zoneId = null,
            bool isActive = true)
        {
            var user = new ApplicationUser
            {
                Email = email,
                UserName = email,
                FullName = fullName,
                ZoneId = zoneId,
                IsActive = isActive,
                LockoutEnabled = true
            };
            var createResult = await UserManager.CreateAsync(user, ValidPassword);
            Assert.True(createResult.Succeeded, string.Join(", ", createResult.Errors.Select(error => error.Code)));
            var roleResult = await UserManager.AddToRoleAsync(user, role);
            Assert.True(roleResult.Succeeded, string.Join(", ", roleResult.Errors.Select(error => error.Code)));
            return user;
        }

        public async Task<ApplicationUser> CreateIdentityUserAsync(User domainUser, string identityRole)
        {
            var user = new ApplicationUser
            {
                Id = domainUser.Id,
                Email = domainUser.Email,
                UserName = domainUser.Email,
                FullName = domainUser.Name,
                ZoneId = domainUser.ZoneId,
                IsActive = domainUser.IsActive,
                LockoutEnabled = true
            };
            var createResult = await UserManager.CreateAsync(user, ValidPassword);
            Assert.True(createResult.Succeeded, string.Join(", ", createResult.Errors.Select(error => error.Code)));
            var roleResult = await UserManager.AddToRoleAsync(user, identityRole);
            Assert.True(roleResult.Succeeded, string.Join(", ", roleResult.Errors.Select(error => error.Code)));
            return user;
        }

        public async ValueTask DisposeAsync()
        {
            await _scope.DisposeAsync();
            await _serviceProvider.DisposeAsync();
            await _connection.DisposeAsync();
        }
    }
}
