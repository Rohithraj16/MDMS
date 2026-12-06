using System.Security.Cryptography;
using MDMS.API.Security;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace MDMS.Tests;

public sealed class JwtSettingsTests
{
    [Fact]
    public void Load_RequiresProductionJwtConfigurationAndAcceptsValidValues()
    {
        var secret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Authentication:Jwt:Key"] = secret,
                ["Authentication:Jwt:Issuer"] = "mdms-test-issuer",
                ["Authentication:Jwt:Audience"] = "mdms-test-audience",
                ["Authentication:Jwt:AccessTokenMinutes"] = "30"
            })
            .Build();

        var settings = JwtSettings.Load(configuration);

        Assert.Equal(secret, settings.Key);
        Assert.Equal("mdms-test-issuer", settings.Issuer);
        Assert.Equal("mdms-test-audience", settings.Audience);
        Assert.Equal(30, settings.AccessTokenMinutes);
    }

    [Fact]
    public void Load_RejectsMissingJwtConfiguration()
    {
        var configuration = new ConfigurationBuilder().Build();

        Assert.Throws<InvalidOperationException>(() => JwtSettings.Load(configuration));
    }

    [Fact]
    public void Load_RejectsSigningKeysShorterThan32Characters()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Authentication:Jwt:Key"] = new string('k', 31),
                ["Authentication:Jwt:Issuer"] = "mdms-test-issuer",
                ["Authentication:Jwt:Audience"] = "mdms-test-audience",
                ["Authentication:Jwt:AccessTokenMinutes"] = "30"
            })
            .Build();

        Assert.Throws<InvalidOperationException>(() => JwtSettings.Load(configuration));
    }
}
