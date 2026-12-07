using System.IdentityModel.Tokens.Jwt;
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
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MDMS.Tests;

public sealed class AuthServiceTests
{
    private const string ValidPassword = "CorrectPassword123!";

    [Fact]
    public async Task Login_UsesIdentityAndIssuesZoneAdminTokenWithoutPersonalClaims()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var domainAdmin = new User
        {
            Name = "Zone Admin",
            Email = "zone.admin@example.test",
            PasswordHash = "not-used",
            Phone = "+910000000000",
            Role = Role.ZoneAdmin
        };
        fixture.DbContext.DomainUsers.Add(domainAdmin);
        await fixture.DbContext.SaveChangesAsync();

        var zone = new Zone
        {
            Name = "Test zone",
            Location = "Test location",
            Pincode = "575001",
            AdminUserId = domainAdmin.Id
        };
        fixture.DbContext.Zones.Add(zone);
        await fixture.DbContext.SaveChangesAsync();

        var user = await fixture.CreateIdentityUserAsync(
            "zone.admin@example.test",
            "Zone Admin",
            "ZoneAdmin",
            zone.Id);

        var result = await fixture.AuthService.LoginAsync(
            " ZONE.ADMIN@example.test ",
            ValidPassword);

        Assert.Equal(LoginResultCode.Success, result.Code);
        var response = Assert.IsType<LoginResponse>(result.Response);
        Assert.Equal("ZoneAdmin", response.Role);
        Assert.Equal(zone.Id, response.ZoneId);
        Assert.Equal("Zone Admin", response.DisplayName);
        Assert.Equal(TimeSpan.Zero, response.ExpiresAtUtc.Offset);

        var token = new JwtSecurityTokenHandler().ReadJwtToken(response.Token);
        Assert.Equal(user.Id.ToString(), token.Claims.Single(claim => claim.Type == "sub").Value);
        Assert.Equal("ZoneAdmin", token.Claims.Single(claim => claim.Type == "role").Value);
        Assert.Equal(zone.Id.ToString(), token.Claims.Single(claim => claim.Type == "zone_id").Value);
        Assert.DoesNotContain(token.Claims, claim =>
            claim.Type is "email" or "phone" or "name" or "PhoneNumber");
    }

    [Fact]
    public async Task Login_ReturnsSameFailureForUnknownEmailAndWrongPasswordAndLocksRepeatedFailures()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var user = await fixture.CreateIdentityUserAsync(
            "user@example.test",
            "Test User",
            "EndUser");

        var unknown = await fixture.AuthService.LoginAsync("missing@example.test", "wrong");
        var firstFailure = await fixture.AuthService.LoginAsync(user.Email!, "wrong");
        var secondFailure = await fixture.AuthService.LoginAsync(user.Email!, "wrong");
        var thirdFailure = await fixture.AuthService.LoginAsync(user.Email!, "wrong");

        Assert.Equal(LoginResultCode.InvalidCredentials, unknown.Code);
        Assert.Equal(LoginResultCode.InvalidCredentials, firstFailure.Code);
        Assert.Equal(LoginResultCode.InvalidCredentials, secondFailure.Code);
        Assert.Equal(LoginResultCode.InvalidCredentials, thirdFailure.Code);
        Assert.True(await fixture.UserManager.IsLockedOutAsync(user));
        Assert.Equal(
            LoginResultCode.InvalidCredentials,
            (await fixture.AuthService.LoginAsync(user.Email!, ValidPassword)).Code);
    }

    [Fact]
    public async Task Login_ReturnsDeactivatedOnlyAfterCredentialsAreValid()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var user = await fixture.CreateIdentityUserAsync(
            "inactive@example.test",
            "Inactive User",
            "EndUser",
            isActive: false);

        var wrongPassword = await fixture.AuthService.LoginAsync(user.Email!, "wrong");
        var correctPassword = await fixture.AuthService.LoginAsync(user.Email!, ValidPassword);

        Assert.Equal(LoginResultCode.InvalidCredentials, wrongPassword.Code);
        Assert.Equal(LoginResultCode.AccountDeactivated, correctPassword.Code);
    }

    [Fact]
    public async Task Login_RejectsWrongSelectedRoleAndRememberMeExtendsLifetime()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var user = await fixture.CreateIdentityUserAsync(
            "enterprise@example.test",
            "Enterprise User",
            "EnterpriseAdmin");

        var wrongRole = await fixture.AuthService.LoginAsync(
            user.Email!, ValidPassword, "ZoneAdmin");
        var remembered = await fixture.AuthService.LoginAsync(
            user.Email!, ValidPassword, "Enterprise", rememberMe: true);

        Assert.Equal(LoginResultCode.InvalidCredentials, wrongRole.Code);
        var response = Assert.IsType<LoginResponse>(remembered.Response);
        Assert.InRange(
            response.ExpiresAtUtc - DateTimeOffset.UtcNow,
            TimeSpan.FromDays(29),
            TimeSpan.FromDays(30));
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
                AccessTokenMinutes = 30
            };
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddHttpContextAccessor();
            services.AddAuthentication();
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

        public async ValueTask DisposeAsync()
        {
            await _scope.DisposeAsync();
            await _serviceProvider.DisposeAsync();
            await _connection.DisposeAsync();
        }
    }
}
