using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MDMS.Tests;

public sealed class IdentityPersistenceTests
{
    [Fact]
    public async Task EnsureCreated_PreservesDomainUsersAndSeedsIdentityRolesWithZoneForeignKey()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options;
        await using var dbContext = new ApplicationDbContext(options);
        await dbContext.Database.EnsureCreatedAsync();

        Assert.Equal("Users", dbContext.Model.FindEntityType(typeof(User))!.GetTableName());
        var identityUser = dbContext.Model.FindEntityType(typeof(ApplicationUser))!;
        Assert.Equal("AspNetUsers", identityUser.GetTableName());

        var zoneForeignKey = identityUser.GetForeignKeys()
            .Single(foreignKey => foreignKey.Properties.Any(
                property => property.Name == nameof(ApplicationUser.ZoneId)));
        Assert.Equal(typeof(Zone), zoneForeignKey.PrincipalEntityType.ClrType);

        var roleNames = await dbContext.Roles
            .Select(role => role.Name)
            .OrderBy(name => name)
            .ToArrayAsync();
        Assert.Equal(new[] { "EndUser", "EnterpriseAdmin", "ZoneAdmin" }, roleNames);
    }
}
