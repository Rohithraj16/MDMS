using MDMS.Application.Accounts;
using MDMS.Infrastructure.Accounts;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MDMS.Tests;

public sealed class AccountServiceTests
{
    [Fact]
    public async Task ProfileUpdateNormalizesDetailsAndRejectsDuplicateEmail()
    {
        await using var fixture = await AccountFixture.CreateAsync();
        var user = NewUser("profile@example.test");
        var otherUser = NewUser("existing@example.test");
        fixture.DbContext.Users.AddRange(user, otherUser);
        await fixture.DbContext.SaveChangesAsync();

        var profile = await fixture.Service.UpdateProfileAsync(
            user.Id, " Updated Name ", " NEW@Example.Test ", " +123456789 ");
        var duplicateEmail = await fixture.Service.UpdateProfileAsync(
            user.Id, "Updated Name", otherUser.Email!, "+123456789");

        Assert.Equal(AccountOperationCode.Success, profile.Code);
        Assert.Equal("new@example.test", profile.Profile!.Email);
        Assert.Equal("Updated Name", profile.Profile.Name);
        Assert.Equal(AccountOperationCode.EmailAlreadyInUse, duplicateEmail.Code);
    }

    [Fact]
    public async Task GetProfileReturnsStoredDetailsForActiveUser()
    {
        await using var fixture = await AccountFixture.CreateAsync();
        var user = NewUser("profile@example.test");
        fixture.DbContext.Users.Add(user);
        await fixture.DbContext.SaveChangesAsync();

        var result = await fixture.Service.GetProfileAsync(user.Id);

        Assert.Equal(AccountOperationCode.Success, result.Code);
        Assert.Equal(new ProfileDetails(user.Id, user.FullName, user.Email!, user.PhoneNumber!), result.Profile);
    }

    private static ApplicationUser NewUser(string email) => new()
    {
        FullName = "Test User",
        Email = email,
        NormalizedEmail = email.ToUpperInvariant(),
        UserName = email,
        NormalizedUserName = email.ToUpperInvariant(),
        PhoneNumber = "+910000000000"
    };

    private sealed class AccountFixture(
        SqliteConnection connection,
        ApplicationDbContext dbContext,
        IAccountService service) : IAsyncDisposable
    {
        public ApplicationDbContext DbContext { get; } = dbContext;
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
            return new AccountFixture(connection, dbContext, new AccountService(dbContext));
        }

        public async ValueTask DisposeAsync()
        {
            await DbContext.DisposeAsync();
            await connection.DisposeAsync();
        }
    }
}
