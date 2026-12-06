using System.Net;
using MDMS.Application.Accounts;
using MDMS.Application.Email;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Accounts;
using MDMS.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace MDMS.Tests;

public sealed class AccountServiceTests
{
    [Fact]
    public async Task ForgotPassword_UsesGenericResponseFlowAndStoresOnlyExpiringTokenHash()
    {
        await using var fixture = await AccountFixture.CreateAsync();
        var user = NewUser("reset@example.test");
        fixture.DbContext.DomainUsers.Add(user);
        await fixture.DbContext.SaveChangesAsync();

        await fixture.Service.RequestPasswordResetAsync("RESET@example.test");
        await fixture.Service.RequestPasswordResetAsync("unknown@example.test");

        var sentEmail = Assert.Single(fixture.Email.Messages);
        Assert.Equal(user.Email, sentEmail.To);
        Assert.Contains("Reset your MDMS password", sentEmail.Subject);
        var hrefStart = sentEmail.HtmlBody.IndexOf("href=\"", StringComparison.Ordinal) + 6;
        var hrefEnd = sentEmail.HtmlBody.IndexOf('"', hrefStart);
        var resetUrl = WebUtility.HtmlDecode(sentEmail.HtmlBody[hrefStart..hrefEnd]);
        var token = Uri.UnescapeDataString(Path.GetFileName(new Uri(resetUrl).AbsolutePath));
        var storedToken = await fixture.DbContext.PasswordResetTokens.SingleAsync();

        Assert.Equal(fixture.Clock.GetUtcNow(), storedToken.CreatedAt);
        Assert.Equal(fixture.Clock.GetUtcNow().AddMinutes(30), storedToken.ExpiresAt);
        Assert.NotEqual(token, storedToken.TokenHash);
        Assert.Equal(PasswordResetTokenStatus.Valid,
            await fixture.Service.ValidatePasswordResetTokenAsync(token));
        Assert.Equal(PasswordResetTokenStatus.Invalid,
            await fixture.Service.ValidatePasswordResetTokenAsync("unknown-token"));
    }

    [Fact]
    public async Task ResetPassword_UpdatesBcryptHashAndRejectsTokenReuseAndExpiry()
    {
        await using var fixture = await AccountFixture.CreateAsync();
        var user = NewUser("reset@example.test");
        fixture.DbContext.DomainUsers.Add(user);
        await fixture.DbContext.SaveChangesAsync();
        await fixture.Service.RequestPasswordResetAsync(user.Email);
        var token = fixture.Email.GetResetToken();

        var reset = await fixture.Service.ResetPasswordAsync(token, "new-password-123");
        var invalidPassword = await fixture.Service.ResetPasswordAsync(token, "short");
        var reuse = await fixture.Service.ResetPasswordAsync(token, "another-password-123");
        var refreshedUser = await fixture.DbContext.DomainUsers.SingleAsync();

        Assert.Equal(AccountOperationCode.Success, reset.Code);
        Assert.Equal(AccountOperationCode.InvalidPassword, invalidPassword.Code);
        Assert.Equal(AccountOperationCode.UsedToken, reuse.Code);
        Assert.True(BCrypt.Net.BCrypt.Verify("new-password-123", refreshedUser.PasswordHash));
        Assert.Equal(PasswordResetTokenStatus.Used,
            await fixture.Service.ValidatePasswordResetTokenAsync(token));

        await fixture.Service.RequestPasswordResetAsync(user.Email);
        var expiredToken = fixture.Email.GetResetToken();
        fixture.Clock.Advance(TimeSpan.FromMinutes(31));
        Assert.Equal(PasswordResetTokenStatus.Expired,
            await fixture.Service.ValidatePasswordResetTokenAsync(expiredToken));
        Assert.Equal(AccountOperationCode.ExpiredToken,
            (await fixture.Service.ResetPasswordAsync(expiredToken, "new-password-123")).Code);
    }

    [Fact]
    public async Task ProfileAndChangePassword_SaveNormalizedDetailsAndRequireCurrentPassword()
    {
        await using var fixture = await AccountFixture.CreateAsync();
        var user = NewUser("profile@example.test");
        fixture.DbContext.DomainUsers.Add(user);
        await fixture.DbContext.SaveChangesAsync();

        var profile = await fixture.Service.UpdateProfileAsync(
            user.Id, " Updated Name ", " NEW@Example.Test ", " +123456789 ");
        var otherUser = NewUser("existing@example.test");
        fixture.DbContext.DomainUsers.Add(otherUser);
        await fixture.DbContext.SaveChangesAsync();
        var duplicateEmail = await fixture.Service.UpdateProfileAsync(
            user.Id, "Updated Name", otherUser.Email, "+123456789");
        var incorrectPassword = await fixture.Service.ChangePasswordAsync(
            user.Id, "incorrect-password", "new-password-123");
        var changedPassword = await fixture.Service.ChangePasswordAsync(
            user.Id, "initial-password", "new-password-123");

        Assert.Equal(AccountOperationCode.Success, profile.Code);
        Assert.Equal("new@example.test", profile.Profile!.Email);
        Assert.Equal("Updated Name", profile.Profile.Name);
        Assert.Equal(AccountOperationCode.EmailAlreadyInUse, duplicateEmail.Code);
        Assert.Equal(AccountOperationCode.CurrentPasswordIncorrect, incorrectPassword.Code);
        Assert.Equal(AccountOperationCode.Success, changedPassword.Code);
        var savedUser = await fixture.DbContext.DomainUsers.SingleAsync(candidate => candidate.Id == user.Id);
        Assert.True(BCrypt.Net.BCrypt.Verify("new-password-123", savedUser.PasswordHash));
    }

    [Fact]
    public async Task GetProfile_ReturnsStoredDetailsForActiveUser()
    {
        await using var fixture = await AccountFixture.CreateAsync();
        var user = NewUser("profile@example.test");
        fixture.DbContext.DomainUsers.Add(user);
        await fixture.DbContext.SaveChangesAsync();

        var result = await fixture.Service.GetProfileAsync(user.Id);

        Assert.Equal(AccountOperationCode.Success, result.Code);
        Assert.Equal(new ProfileDetails(user.Id, user.Name, user.Email, user.Phone), result.Profile);
    }

    private static User NewUser(string email) => new()
    {
        Name = "Test User",
        Email = email,
        PasswordHash = BCrypt.Net.BCrypt.HashPassword("initial-password"),
        Phone = "+910000000000",
        Role = Role.EndUser
    };

    private sealed class AccountFixture(
        SqliteConnection connection,
        ApplicationDbContext dbContext,
        TestClock clock,
        RecordingEmailService email,
        IAccountService service) : IAsyncDisposable
    {
        public ApplicationDbContext DbContext { get; } = dbContext;
        public TestClock Clock { get; } = clock;
        public RecordingEmailService Email { get; } = email;
        public IAccountService Service { get; } = service;

        public static async Task<AccountFixture> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlite(connection)
                .Options;
            var dbContext = new ApplicationDbContext(options);
            await dbContext.Database.EnsureCreatedAsync();
            var clock = new TestClock(new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero));
            var email = new RecordingEmailService();
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["FrontendBaseUrl"] = "https://mdms.example.test"
                })
                .Build();
            var service = new AccountService(
                dbContext,
                email,
                configuration,
                clock,
                NullLogger<AccountService>.Instance);
            return new AccountFixture(connection, dbContext, clock, email, service);
        }

        public async ValueTask DisposeAsync()
        {
            await DbContext.DisposeAsync();
            await connection.DisposeAsync();
        }
    }

    private sealed class TestClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan duration) => _now = _now.Add(duration);
    }

    private sealed class RecordingEmailService : IEmailService
    {
        public List<EmailMessage> Messages { get; } = [];

        public Task SendAsync(
            string to,
            string subject,
            string htmlBody,
            CancellationToken cancellationToken = default)
        {
            Messages.Add(new EmailMessage(to, subject, htmlBody));
            return Task.CompletedTask;
        }

        public Task SendCredentialsAsync(
            string to,
            string loginEmail,
            string password,
            CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public string GetResetToken()
        {
            var message = Messages[^1];
            var hrefStart = message.HtmlBody.IndexOf("href=\"", StringComparison.Ordinal) + 6;
            var hrefEnd = message.HtmlBody.IndexOf('"', hrefStart);
            var resetUrl = WebUtility.HtmlDecode(message.HtmlBody[hrefStart..hrefEnd]);
            return Uri.UnescapeDataString(Path.GetFileName(new Uri(resetUrl).AbsolutePath));
        }
    }

    private sealed record EmailMessage(string To, string Subject, string HtmlBody);
}
