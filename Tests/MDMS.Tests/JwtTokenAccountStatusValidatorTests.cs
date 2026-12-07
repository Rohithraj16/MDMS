using MDMS.API.Security;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Identity;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MDMS.Tests;

public sealed class JwtTokenAccountStatusValidatorTests
{
    [Fact]
    public async Task IsActiveAsyncRejectsInactiveAndMissingUsers()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var dbContext = new ApplicationDbContext(options);
        var user = new ApplicationUser
        {
            FullName = "Test User",
            UserName = "test@example.test",
            IsActive = true,
            SecurityStamp = "stamp-1"
        };
        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync();

        Assert.True(await JwtTokenAccountStatusValidator.IsActiveAsync(dbContext, user.Id));
        Assert.True(await JwtTokenAccountStatusValidator.IsActiveAsync(dbContext, user.Id, "stamp-1"));
        Assert.False(await JwtTokenAccountStatusValidator.IsActiveAsync(dbContext, user.Id, "stamp-2"));

        user.IsActive = false;
        await dbContext.SaveChangesAsync();
        Assert.False(await JwtTokenAccountStatusValidator.IsActiveAsync(dbContext, user.Id));
        Assert.False(await JwtTokenAccountStatusValidator.IsActiveAsync(dbContext, Guid.NewGuid()));
    }
}
