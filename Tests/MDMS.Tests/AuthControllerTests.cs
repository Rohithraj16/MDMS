using System.Security.Claims;
using System.IdentityModel.Tokens.Jwt;
using MDMS.API.Controllers;
using MDMS.API.Security;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using Xunit;

namespace MDMS.Tests;

public sealed class AuthControllerTests
{
    private const string TestSecret = "test-secret-value-that-is-at-least-thirty-two-bytes";
    private static readonly JwtSettings Settings = new()
    {
        Secret = TestSecret,
        Issuer = "mdms-tests",
        Audience = "mdms-test-client",
        ExpiryMinutes = 30
    };

    [Fact]
    public async Task Login_NormalizesEmail_ReturnsJwtAndSafeUserWithRequiredClaims()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var user = NewUser("User@Example.Test", "Correct-password");
        fixture.DbContext.DomainUsers.Add(user);
        await fixture.DbContext.SaveChangesAsync();

        var result = await fixture.Controller.Login(
            new LoginRequest("  USER@example.test ", "Correct-password"), CancellationToken.None);
        var response = Assert.IsType<LoginResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        var claims = new JwtSecurityTokenHandler().ReadJwtToken(response.Token).Claims
            .ToDictionary(claim => claim.Type, claim => claim.Value);

        Assert.Equal(user.Id, response.User.Id);
        Assert.Equal("user@example.test", response.User.Email);
        Assert.Equal(nameof(Role.EndUser), response.User.Role);
        Assert.False(claims.ContainsKey("PasswordHash"));
        Assert.Equal(user.Id.ToString(), claims["userId"]);
        Assert.Equal(nameof(Role.EndUser), claims["role"]);
        Assert.Equal(string.Empty, claims["zoneId"]);
        var principal = new JwtSecurityTokenHandler().ValidateToken(
            response.Token,
            new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = Settings.Issuer,
                ValidateAudience = true,
                ValidAudience = Settings.Audience,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Settings.Secret)),
                ValidateLifetime = true,
                ClockSkew = TimeSpan.Zero
            },
            out _);
        Assert.Equal(user.Id.ToString(), principal.FindFirst("userId")?.Value);
    }

    [Fact]
    public async Task Login_ReturnsDifferentErrorCodesForUnknownWrongPasswordAndDeactivatedAccounts()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var activeUser = NewUser("active@example.test", "Correct-password");
        var deactivatedUser = NewUser("inactive@example.test", "Correct-password", isActive: false);
        fixture.DbContext.DomainUsers.AddRange(activeUser, deactivatedUser);
        await fixture.DbContext.SaveChangesAsync();

        var unknown = await fixture.Controller.Login(
            new LoginRequest("missing@example.test", "anything"), CancellationToken.None);
        var wrongPassword = await fixture.Controller.Login(
            new LoginRequest(activeUser.Email, "wrong-password"), CancellationToken.None);
        var deactivated = await fixture.Controller.Login(
            new LoginRequest(deactivatedUser.Email, "Correct-password"), CancellationToken.None);

        Assert.Equal("AUTH_UNKNOWN_EMAIL", Assert.IsType<AuthErrorResponse>(
            Assert.IsType<UnauthorizedObjectResult>(unknown.Result).Value).ErrorCode);
        Assert.Equal("AUTH_WRONG_PASSWORD", Assert.IsType<AuthErrorResponse>(
            Assert.IsType<UnauthorizedObjectResult>(wrongPassword.Result).Value).ErrorCode);
        Assert.Equal("AUTH_ACCOUNT_DEACTIVATED", Assert.IsType<AuthErrorResponse>(
            Assert.IsType<UnauthorizedObjectResult>(deactivated.Result).Value).ErrorCode);
    }

    [Fact]
    public async Task Me_ReturnsUserFromTokenAndRejectsDeactivatedAccounts()
    {
        await using var fixture = await AuthFixture.CreateAsync();
        var user = NewUser("me@example.test", "Correct-password");
        fixture.DbContext.DomainUsers.Add(user);
        await fixture.DbContext.SaveChangesAsync();
        var token = new JwtTokenService(Settings).CreateToken(user).Token;
        var claims = new JwtSecurityTokenHandler().ReadJwtToken(token).Claims;
        fixture.Controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"))
            }
        };

        var result = await fixture.Controller.Me(CancellationToken.None);
        var response = Assert.IsType<AuthUserResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal(user.Id, response.Id);
        Assert.Equal(user.Email, response.Email);

        user.IsActive = false;
        await fixture.DbContext.SaveChangesAsync();
        var deactivatedResult = await fixture.Controller.Me(CancellationToken.None);
        Assert.Equal("AUTH_ACCOUNT_DEACTIVATED", Assert.IsType<AuthErrorResponse>(
            Assert.IsType<UnauthorizedObjectResult>(deactivatedResult.Result).Value).ErrorCode);
    }

    private static User NewUser(string email, string password, bool isActive = true) => new()
    {
        Name = "Test User",
        Email = email,
        PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
        Phone = "+910000000000",
        Role = Role.EndUser,
        IsActive = isActive,
        DeactivatedAt = isActive ? null : DateTimeOffset.UtcNow
    };

    private sealed class AuthFixture(SqliteConnection connection, ApplicationDbContext dbContext)
        : IAsyncDisposable
    {
        public ApplicationDbContext DbContext { get; } = dbContext;

        public AuthController Controller { get; } =
            new(dbContext, new JwtTokenService(Settings));

        public static async Task<AuthFixture> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlite(connection)
                .Options;
            var dbContext = new ApplicationDbContext(options);
            await dbContext.Database.EnsureCreatedAsync();
            return new AuthFixture(connection, dbContext);
        }

        public async ValueTask DisposeAsync()
        {
            await DbContext.DisposeAsync();
            await connection.DisposeAsync();
        }
    }
}
