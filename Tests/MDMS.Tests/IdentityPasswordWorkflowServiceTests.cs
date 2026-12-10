using System.Net;
using System.Xml.Linq;
using MDMS.Application.Accounts;
using MDMS.Application.Email;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Accounts;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Identity;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MDMS.Tests;

public sealed class IdentityPasswordWorkflowServiceTests
{
    private const string StrongPassword = "InitialPassword123!";

    [Fact]
    public async Task ForgotPasswordStoresHashedTokenInvalidatesPreviousAndResetsOnce()
    {
        await using var fixture = await PasswordWorkflowFixture.CreateAsync();
        var user = await fixture.CreateUserAsync("reset@example.test", hasPassword: true);

        await fixture.Service.RequestPasswordResetAsync(user.Email!);
        var firstMessage = Assert.Single(fixture.Email.Messages);
        var firstLink = GetLink(firstMessage.HtmlBody);
        var firstToken = ParseQuery(firstLink.Query)["token"];

        // Requesting another reset invalidates the first token
        await fixture.Service.RequestPasswordResetAsync(user.Email!);
        await fixture.Service.RequestPasswordResetAsync("missing@example.test");

        Assert.Equal(2, fixture.Email.Messages.Count);
        var secondMessage = fixture.Email.Messages[1];
        Assert.Equal(user.Email, secondMessage.To);
        var secondLink = GetLink(secondMessage.HtmlBody);
        Assert.Equal("/reset-password", secondLink.AbsolutePath);
        var secondQuery = ParseQuery(secondLink.Query);
        Assert.False(secondQuery.ContainsKey("email"));
        var secondToken = secondQuery["token"];

        // Stored hash must NOT match raw token
        var storedTokens = await fixture.DbContext.PasswordResetTokens.ToListAsync();
        Assert.Equal(2, storedTokens.Count);
        Assert.DoesNotContain(storedTokens, t => t.TokenHash == secondToken);

        // First token was invalidated when second was issued
        var oldTokenResult = await fixture.Service.ResetPasswordAsync(firstToken, "UpdatedPassword123!");
        Assert.Equal(PasswordWorkflowStatus.InvalidToken, oldTokenResult.Status);

        var invalidPassword = await fixture.Service.ResetPasswordAsync(secondToken, "weak");
        var reset = await fixture.Service.ResetPasswordAsync(secondToken, "UpdatedPassword123!");
        var reuse = await fixture.Service.ResetPasswordAsync(secondToken, "AnotherPassword123!");

        Assert.Equal(PasswordWorkflowStatus.PasswordPolicyFailed, invalidPassword.Status);
        Assert.Equal(PasswordWorkflowStatus.Success, reset.Status);
        Assert.Equal(PasswordWorkflowStatus.InvalidToken, reuse.Status);
        Assert.True(await fixture.UserManager.CheckPasswordAsync(user, "UpdatedPassword123!"));

        var domainUser = await fixture.DbContext.DomainUsers.AsNoTracking().SingleAsync(u => u.Id == user.Id);
        Assert.True(BCrypt.Net.BCrypt.Verify("UpdatedPassword123!", domainUser.PasswordHash));
        Assert.Equal(2, domainUser.TokenVersion);

        // Confirmation email sent after reset
        Assert.Equal(3, fixture.Email.Messages.Count);
        Assert.Contains("changed", fixture.Email.Messages[2].Subject, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ExpiredResetTokenIsRejected()
    {
        await using var fixture = await PasswordWorkflowFixture.CreateAsync();
        var user = await fixture.CreateUserAsync("expired@example.test", hasPassword: true);

        await fixture.Service.RequestPasswordResetAsync(user.Email!);
        var message = Assert.Single(fixture.Email.Messages);
        var rawToken = ParseQuery(GetLink(message.HtmlBody).Query)["token"];

        var tokenRow = await fixture.DbContext.PasswordResetTokens.SingleAsync(t => t.UserId == user.Id);
        tokenRow.ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1);
        await fixture.DbContext.SaveChangesAsync();

        Assert.False(await fixture.Service.ValidatePasswordResetTokenAsync(rawToken));
        var reset = await fixture.Service.ResetPasswordAsync(rawToken, "UpdatedPassword123!");
        Assert.Equal(PasswordWorkflowStatus.InvalidToken, reset.Status);
    }

    [Fact]
    public async Task SetupLinkCompletesPasswordlessIdentityAccount()
    {
        await using var fixture = await PasswordWorkflowFixture.CreateAsync();
        var user = await fixture.CreateUserAsync("setup@example.test", hasPassword: false);

        await fixture.Service.SendAccountSetupLinkAsync(user.Id);

        var message = Assert.Single(fixture.Email.Messages);
        var link = GetLink(message.HtmlBody);
        Assert.Equal("/setup-account", link.AbsolutePath);
        var query = ParseQuery(link.Query);

        var setup = await fixture.Service.CompleteAccountSetupAsync(
            query["email"],
            query["token"],
            StrongPassword);
        var repeatedSetup = await fixture.Service.CompleteAccountSetupAsync(
            query["email"],
            query["token"],
            "AnotherPassword123!");

        Assert.Equal(PasswordWorkflowStatus.Success, setup.Status);
        Assert.Equal(PasswordWorkflowStatus.AccountAlreadySetup, repeatedSetup.Status);
        Assert.True(await fixture.UserManager.CheckPasswordAsync(user, StrongPassword));
    }

    [Fact]
    public async Task InactiveAccountsDoNotReceiveResetMailAndCannotReset()
    {
        await using var fixture = await PasswordWorkflowFixture.CreateAsync();
        var user = await fixture.CreateUserAsync("inactive@example.test", hasPassword: true, isActive: false);

        await fixture.Service.RequestPasswordResetAsync(user.Email!);
        var reset = await fixture.Service.ResetPasswordAsync(
            "not-a-token",
            "UpdatedPassword123!");

        Assert.Empty(fixture.Email.Messages);
        Assert.Equal(PasswordWorkflowStatus.InvalidToken, reset.Status);
    }

    [Fact]
    public async Task ChangePasswordRequiresCurrentPasswordAndIdentityPolicy()
    {
        await using var fixture = await PasswordWorkflowFixture.CreateAsync();
        var user = await fixture.CreateUserAsync("change@example.test", hasPassword: true);

        var wrongCurrentPassword = await fixture.Service.ChangePasswordAsync(
            user.Id,
            "wrong-password",
            "UpdatedPassword123!");
        var weakPassword = await fixture.Service.ChangePasswordAsync(
            user.Id,
            StrongPassword,
            "weak");
        var changed = await fixture.Service.ChangePasswordAsync(
            user.Id,
            StrongPassword,
            "UpdatedPassword123!");

        Assert.Equal(PasswordWorkflowStatus.CurrentPasswordIncorrect, wrongCurrentPassword.Status);
        Assert.Equal(PasswordWorkflowStatus.PasswordPolicyFailed, weakPassword.Status);
        Assert.Equal(PasswordWorkflowStatus.Success, changed.Status);
        Assert.True(await fixture.UserManager.CheckPasswordAsync(user, "UpdatedPassword123!"));
    }

    private static Uri GetLink(string htmlBody)
    {
        var start = htmlBody.IndexOf("href=\"", StringComparison.Ordinal) + 6;
        var end = htmlBody.IndexOf('"', start);
        return new Uri(WebUtility.HtmlDecode(htmlBody[start..end]));
    }

    private static Dictionary<string, string> ParseQuery(string query) =>
        query.TrimStart('?')
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Split('=', 2))
            .ToDictionary(
                parts => Uri.UnescapeDataString(parts[0]),
                parts => Uri.UnescapeDataString(parts[1]),
                StringComparer.Ordinal);

    private sealed class PasswordWorkflowFixture(
        SqliteConnection connection,
        ServiceProvider serviceProvider,
        AsyncServiceScope scope,
        RecordingEmailSender email) : IAsyncDisposable
    {
        public ApplicationDbContext DbContext { get; } =
            scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        public UserManager<ApplicationUser> UserManager { get; } =
            scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        public IPasswordWorkflowService Service { get; } =
            scope.ServiceProvider.GetRequiredService<IPasswordWorkflowService>();
        public RecordingEmailSender Email { get; } = email;

        public static async Task<PasswordWorkflowFixture> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var email = new RecordingEmailSender();
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["FRONTEND_URL"] = "https://mdms.example.test"
                })
                .Build();
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddDataProtection();
            services.Configure<KeyManagementOptions>(options => options.XmlRepository = new InMemoryXmlRepository());
            services.AddSingleton<IConfiguration>(configuration);
            services.AddSingleton<IEmailSender>(email);
            services.AddSingleton(TimeProvider.System);
            services.AddDbContext<ApplicationDbContext>(options => options.UseSqlite(connection));
            services.AddIdentityCore<ApplicationUser>(options =>
                {
                    options.Password.RequiredLength = 8;
                    options.Password.RequireUppercase = true;
                    options.Password.RequireLowercase = true;
                    options.Password.RequireDigit = true;
                    options.Password.RequireNonAlphanumeric = true;
                    options.User.RequireUniqueEmail = true;
                })
                .AddRoles<IdentityRole<Guid>>()
                .AddEntityFrameworkStores<ApplicationDbContext>()
                .AddDefaultTokenProviders();
            services.Configure<DataProtectionTokenProviderOptions>(options =>
                options.TokenLifespan = TimeSpan.FromMinutes(30));
            services.AddScoped<IPasswordWorkflowService, IdentityPasswordWorkflowService>();

            var serviceProvider = services.BuildServiceProvider();
            var scope = serviceProvider.CreateAsyncScope();
            var fixture = new PasswordWorkflowFixture(connection, serviceProvider, scope, email);
            await fixture.DbContext.Database.EnsureCreatedAsync();
            return fixture;
        }

        public async Task<ApplicationUser> CreateUserAsync(
            string email,
            bool hasPassword,
            bool isActive = true)
        {
            var domainUser = new User
            {
                Name = "Test User",
                Email = email,
                PasswordHash = hasPassword ? BCrypt.Net.BCrypt.HashPassword(StrongPassword) : "pending",
                Phone = "+910000000000",
                Role = Role.EndUser,
                IsActive = isActive
            };
            DbContext.DomainUsers.Add(domainUser);
            await DbContext.SaveChangesAsync();

            var user = new ApplicationUser
            {
                Id = domainUser.Id,
                UserName = email,
                Email = email,
                FullName = "Test User",
                IsActive = isActive
            };
            var result = hasPassword
                ? await UserManager.CreateAsync(user, StrongPassword)
                : await UserManager.CreateAsync(user);
            Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(error => error.Description)));
            return user;
        }

        public async ValueTask DisposeAsync()
        {
            await scope.DisposeAsync();
            await serviceProvider.DisposeAsync();
            await connection.DisposeAsync();
        }
    }

    private sealed class RecordingEmailSender : IEmailSender
    {
        public List<EmailMessage> Messages { get; } = [];

        public Task SendEmailAsync(
            string to,
            string subject,
            string htmlBody,
            CancellationToken cancellationToken = default) =>
            SendEmailAsync(to, subject, htmlBody, null, cancellationToken);

        public Task SendEmailAsync(
            string to,
            string subject,
            string htmlBody,
            string? textBody,
            CancellationToken cancellationToken = default)
        {
            Messages.Add(new EmailMessage(to, subject, htmlBody, textBody));
            return Task.CompletedTask;
        }
    }

    private sealed record EmailMessage(string To, string Subject, string HtmlBody, string? TextBody);

    private sealed class InMemoryXmlRepository : IXmlRepository
    {
        private readonly List<XElement> elements = [];

        public IReadOnlyCollection<XElement> GetAllElements() => elements.Select(element => new XElement(element)).ToArray();

        public void StoreElement(XElement element, string friendlyName) => elements.Add(new XElement(element));
    }
}
