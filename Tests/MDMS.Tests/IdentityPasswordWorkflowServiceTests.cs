using System.Net;
using System.Security.Cryptography;
using System.Text;
using MDMS.Application.Accounts;
using MDMS.Application.Email;
using MDMS.Infrastructure.Accounts;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Identity;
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
    public async Task ForgotPasswordStoresOnlyTokenHashAndTokenCannotBeReused()
    {
        await using var fixture = await PasswordWorkflowFixture.CreateAsync();
        var user = await fixture.CreateUserAsync("reset@example.test", hasPassword: true);

        await fixture.Service.RequestPasswordResetAsync(user.Email!);
        await fixture.Service.RequestPasswordResetAsync("missing@example.test");

        var message = Assert.Single(fixture.Email.Messages);
        Assert.Equal(user.Email, message.To);
        var link = GetLink(message.HtmlBody);
        Assert.Equal("/reset-password", link.AbsolutePath);
        var query = ParseQuery(link.Query);
        Assert.False(query.ContainsKey("email"));

        var invalidPassword = await fixture.Service.ResetPasswordAsync(
            query["token"],
            "weak");
        var reset = await fixture.Service.ResetPasswordAsync(
            query["token"],
            "UpdatedPassword123!");
        var reuse = await fixture.Service.ResetPasswordAsync(
            query["token"],
            "AnotherPassword123!");

        Assert.Equal(PasswordWorkflowStatus.PasswordPolicyFailed, invalidPassword.Status);
        Assert.Equal(PasswordWorkflowStatus.Success, reset.Status);
        Assert.Equal(PasswordWorkflowStatus.InvalidToken, reuse.Status);
        Assert.True(await fixture.UserManager.CheckPasswordAsync(user, "UpdatedPassword123!"));
        var storedToken = Assert.Single(await fixture.DbContext.PasswordResetTokens.ToListAsync());
        Assert.NotEqual(query["token"], storedToken.TokenHash);
        Assert.NotNull(storedToken.UsedAt);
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
    public async Task ExpiredResetTokenIsRejected()
    {
        await using var fixture = await PasswordWorkflowFixture.CreateAsync();
        var user = await fixture.CreateUserAsync("expired@example.test", hasPassword: true);
        const string rawToken = "expired-raw-token";
        fixture.DbContext.PasswordResetTokens.Add(new MDMS.Domain.Entities.PasswordResetToken
        {
            UserId = user.Id,
            TokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken))),
            CreatedAt = DateTimeOffset.UtcNow.AddHours(-1),
            ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1)
        });
        await fixture.DbContext.SaveChangesAsync();

        var result = await fixture.Service.ResetPasswordAsync(rawToken, "UpdatedPassword123!");

        Assert.Equal(PasswordWorkflowStatus.InvalidToken, result.Status);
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
                    ["FrontendBaseUrl"] = "https://mdms.example.test"
                })
                .Build();
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddDataProtection();
            services.AddSingleton<TimeProvider>(TimeProvider.System);
            services.AddSingleton<IConfiguration>(configuration);
            services.AddSingleton<IEmailSender>(email);
            services.AddSingleton<IEmailQueue>(new InlineEmailQueue(email));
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
            var user = new ApplicationUser
            {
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
            CancellationToken cancellationToken = default)
        {
            Messages.Add(new EmailMessage(to, subject, htmlBody));
            return Task.CompletedTask;
        }
    }

    private sealed class InlineEmailQueue(RecordingEmailSender email) : IEmailQueue
    {
        public bool TryEnqueue(string to, string subject, string htmlBody)
        {
            email.SendEmailAsync(to, subject, htmlBody).GetAwaiter().GetResult();
            return true;
        }
    }

    private sealed record EmailMessage(string To, string Subject, string HtmlBody);
}
