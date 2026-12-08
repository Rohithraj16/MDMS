using System.Security.Claims;
using System.Text;
using System.Collections.Concurrent;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Application.Email;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using Xunit;

namespace MDMS.Tests;

public sealed class ApiIntegrationTestFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string JwtSigningKey = "integration-test-key-with-at-least-32-characters";
    public const string TestPassword = "IntegrationTest!123";
    public const string JwtIssuer = "MDMS-tests";
    public const string JwtAudience = "MDMS-test-client";

    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly Dictionary<string, string?> _originalEnvironmentValues = new(StringComparer.Ordinal);

    public HttpClient Client { get; private set; } = null!;
    public ApiSeedData SeedData { get; private set; } = null!;
    public RecordingIntegrationEmailSender EmailSender { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] =
                    "Host=localhost;Port=5432;Database=mdms_test;Username=test;Password=test",
                ["Authentication:Jwt:Key"] = JwtSigningKey,
                ["Authentication:Jwt:Issuer"] = JwtIssuer,
                ["Authentication:Jwt:Audience"] = JwtAudience,
                ["Authentication:Jwt:AccessTokenMinutes"] = "30",
                ["Cors:AllowedOrigins:0"] = "http://localhost:5173",
                ["FrontendBaseUrl"] = "http://localhost:5173",
                ["Seed:DefaultPassword"] = TestPassword
            });
        });
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IEmailSender>();
            services.AddSingleton(EmailSender);
            services.AddSingleton<IEmailSender>(provider => provider.GetRequiredService<RecordingIntegrationEmailSender>());
            services.RemoveAll<IDbContextOptionsConfiguration<ApplicationDbContext>>();
            services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
            services.RemoveAll<ApplicationDbContext>();
            services.AddDbContext<ApplicationDbContext>(options => options.UseSqlite(_connection));
        });
    }

    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", "Testing");
        SetEnvironmentVariable("ConnectionStrings__DefaultConnection",
            "Host=localhost;Port=5432;Database=mdms_test;Username=test;Password=test");
        SetEnvironmentVariable("Authentication__Jwt__Key", JwtSigningKey);
        SetEnvironmentVariable("Authentication__Jwt__Issuer", JwtIssuer);
        SetEnvironmentVariable("Authentication__Jwt__Audience", JwtAudience);
        SetEnvironmentVariable("Authentication__Jwt__AccessTokenMinutes", "30");
        SetEnvironmentVariable("Cors__AllowedOrigins__0", "http://localhost:5173");
        SetEnvironmentVariable("Seed__DefaultPassword", TestPassword);
        try
        {
            Client = CreateClient();
        }
        finally
        {
            RestoreEnvironmentVariables();
        }

        await using var scope = Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await dbContext.Database.EnsureCreatedAsync();

        var enterprise = NewDomainUser("enterprise@test.example", "Enterprise", Role.Enterprise);
        var zoneAdminA = NewDomainUser("admin.a@test.example", "Zone Admin A", Role.ZoneAdmin);
        var zoneAdminB = NewDomainUser("admin.b@test.example", "Zone Admin B", Role.ZoneAdmin);
        var zoneA = NewZone("Test Zone A", zoneAdminA.Id);
        var zoneB = NewZone("Test Zone B", zoneAdminB.Id);

        dbContext.DomainUsers.AddRange(enterprise, zoneAdminA, zoneAdminB);
        await dbContext.SaveChangesAsync();

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        await CreateIdentityUserAsync(userManager, enterprise, "EnterpriseAdmin");
        await CreateIdentityUserAsync(userManager, zoneAdminA, "ZoneAdmin");
        await CreateIdentityUserAsync(userManager, zoneAdminB, "ZoneAdmin");

        dbContext.Zones.AddRange(zoneA, zoneB);
        await dbContext.SaveChangesAsync();
        zoneAdminA.ZoneId = zoneA.Id;
        zoneAdminB.ZoneId = zoneB.Id;
        await dbContext.SaveChangesAsync();

        await SetIdentityZoneAsync(userManager, zoneAdminA.Id, zoneA.Id);
        await SetIdentityZoneAsync(userManager, zoneAdminB.Id, zoneB.Id);

        var customerA1 = NewDomainUser("customer.a1@test.example", "Customer A1", Role.EndUser, zoneA.Id);
        var customerA2 = NewDomainUser("customer.a2@test.example", "Customer A2", Role.EndUser, zoneA.Id);
        var customerB1 = NewDomainUser("customer.b1@test.example", "Customer B1", Role.EndUser, zoneB.Id);
        var customerB2 = NewDomainUser("customer.b2@test.example", "Customer B2", Role.EndUser, zoneB.Id, isActive: false);
        dbContext.DomainUsers.AddRange(customerA1, customerA2, customerB1, customerB2);
        await dbContext.SaveChangesAsync();
        await CreateIdentityUserAsync(userManager, customerA1, "EndUser");
        await CreateIdentityUserAsync(userManager, customerA2, "EndUser");
        await CreateIdentityUserAsync(userManager, customerB1, "EndUser");
        await CreateIdentityUserAsync(userManager, customerB2, "EndUser");

        var meterA1 = NewMeter("TEST-A1-01", customerA1.Id, zoneA.Id);
        var meterA2 = NewMeter("TEST-A2-01", customerA2.Id, zoneA.Id);
        var meterB1 = NewMeter("TEST-B1-01", customerB1.Id, zoneB.Id);
        var meterB2 = NewMeter("TEST-B2-01", customerB2.Id, zoneB.Id);
        dbContext.Meters.AddRange(meterA1, meterA2, meterB1, meterB2);
        await dbContext.SaveChangesAsync();

        SeedData = new ApiSeedData(
            enterprise.Id,
            zoneAdminA.Id,
            zoneAdminB.Id,
            customerA1.Id,
            customerA2.Id,
            customerB1.Id,
            customerB2.Id,
            zoneA.Id,
            zoneB.Id,
            meterA1.Id,
            meterA2.Id,
            meterB1.Id);
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        Client?.Dispose();
        Dispose();
        await _connection.DisposeAsync();
    }

    public async Task<Guid> CreateAdditionalEndUserAsync(string email, Guid zoneId)
    {
        await using var scope = Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var domainUser = NewDomainUser(email, "Additional Test Customer", Role.EndUser, zoneId);
        dbContext.DomainUsers.Add(domainUser);
        await dbContext.SaveChangesAsync();
        await CreateIdentityUserAsync(userManager, domainUser, "EndUser");
        return domainUser.Id;
    }

    public async Task<Guid> CreateIdentityOnlyEnterpriseAdminAsync(string email)
    {
        await using var scope = Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = "Identity Only Enterprise Admin",
            IsActive = true,
            LockoutEnabled = true
        };
        EnsureSucceeded(await userManager.CreateAsync(user, TestPassword));
        EnsureSucceeded(await userManager.AddToRoleAsync(user, "EnterpriseAdmin"));
        return user.Id;
    }

    public async Task<Guid> CreateIdentityOnlyZoneAdminAsync(string email, Guid zoneId)
    {
        await using var scope = Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = "Identity Only Zone Admin",
            ZoneId = zoneId,
            IsActive = true,
            LockoutEnabled = true
        };
        EnsureSucceeded(await userManager.CreateAsync(user, TestPassword));
        EnsureSucceeded(await userManager.AddToRoleAsync(user, "ZoneAdmin"));
        return user.Id;
    }

    public async Task DeactivateIdentityUserAsync(Guid userId)
    {
        await using var scope = Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByIdAsync(userId.ToString())
            ?? throw new InvalidOperationException("Integration test user was not found.");
        user.IsActive = false;
        user.DeactivatedAtUtc = DateTimeOffset.UtcNow;
        var result = await userManager.UpdateAsync(user);
        EnsureSucceeded(result);
    }

    private static async Task CreateIdentityUserAsync(
        UserManager<ApplicationUser> userManager,
        User domainUser,
        string role)
    {
        var identityUser = new ApplicationUser
        {
            Id = domainUser.Id,
            UserName = domainUser.Email,
            Email = domainUser.Email,
            FullName = domainUser.Name,
            PhoneNumber = domainUser.Phone,
            ZoneId = domainUser.ZoneId,
            IsActive = domainUser.IsActive,
            DeactivatedAtUtc = domainUser.DeactivatedAt,
            LockoutEnabled = true
        };
        EnsureSucceeded(await userManager.CreateAsync(identityUser, TestPassword));
        EnsureSucceeded(await userManager.AddToRoleAsync(identityUser, role));
    }

    private static async Task SetIdentityZoneAsync(UserManager<ApplicationUser> userManager, Guid userId, Guid zoneId)
    {
        var user = await userManager.FindByIdAsync(userId.ToString())
            ?? throw new InvalidOperationException("Integration test Identity user was not found.");
        user.ZoneId = zoneId;
        EnsureSucceeded(await userManager.UpdateAsync(user));
    }

    private static void EnsureSucceeded(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Could not configure integration test identity: {string.Join(", ", result.Errors.Select(error => error.Code))}");
        }
    }

    private void SetEnvironmentVariable(string name, string value)
    {
        _originalEnvironmentValues[name] = Environment.GetEnvironmentVariable(name);
        Environment.SetEnvironmentVariable(name, value);
    }

    private void RestoreEnvironmentVariables()
    {
        foreach (var (name, value) in _originalEnvironmentValues)
            Environment.SetEnvironmentVariable(name, value);
        _originalEnvironmentValues.Clear();
    }

    private static User NewDomainUser(
        string email,
        string name,
        Role role,
        Guid? zoneId = null,
        bool isActive = true) => new()
    {
        Email = email,
        Name = name,
        PasswordHash = "not-used-by-identity-tests",
        Phone = "+10000000000",
        Role = role,
        ZoneId = zoneId,
        IsActive = isActive,
        DeactivatedAt = isActive ? null : DateTimeOffset.UtcNow
    };

    private static Zone NewZone(string name, Guid adminUserId) => new()
    {
        Name = name,
        Location = "Test location",
        Pincode = "12345",
        Latitude = 1.25m,
        Longitude = 2.5m,
        AdminUserId = adminUserId,
        Status = ZoneStatus.Active
    };

    private static Meter NewMeter(string number, Guid customerId, Guid zoneId) => new()
    {
        MeterNumber = number,
        OwnerUserId = customerId,
        ZoneId = zoneId,
        Status = MeterStatus.Active,
        InstalledDate = DateTimeOffset.UtcNow,
        TariffCategory = TariffCategory.Residential
    };
}

public sealed class RecordingIntegrationEmailSender : IEmailSender
{
    private readonly ConcurrentQueue<RecordedIntegrationEmail> _messages = new();

    public IReadOnlyCollection<RecordedIntegrationEmail> Messages => _messages.ToArray();

    public Task SendEmailAsync(string to, string subject, string htmlBody, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _messages.Enqueue(new RecordedIntegrationEmail(to, subject, htmlBody));
        return Task.CompletedTask;
    }
}

public sealed record RecordedIntegrationEmail(string To, string Subject, string HtmlBody);

public sealed record ApiSeedData(
    Guid EnterpriseAdminId,
    Guid ZoneAdminAId,
    Guid ZoneAdminBId,
    Guid CustomerA1Id,
    Guid CustomerA2Id,
    Guid CustomerB1Id,
    Guid CustomerB2Id,
    Guid ZoneAId,
    Guid ZoneBId,
    Guid MeterA1Id,
    Guid MeterA2Id,
    Guid MeterB1Id);

internal static class TestJwtFactory
{
    public static string CreateEnterpriseAdminToken(Guid userId, TimeSpan? lifetime = null) =>
        CreateToken(userId, "EnterpriseAdmin", lifetime: lifetime);

    public static string CreateZoneAdminToken(Guid userId, Guid zoneId, TimeSpan? lifetime = null) =>
        CreateToken(userId, "ZoneAdmin", zoneId, lifetime);

    public static string CreateEndUserToken(Guid userId, TimeSpan? lifetime = null) =>
        CreateToken(userId, "EndUser", lifetime: lifetime);

    public static string CreateToken(
        Guid userId,
        string role,
        Guid? zoneId = null,
        TimeSpan? lifetime = null)
    {
        var now = DateTime.UtcNow;
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new("role", role),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N"))
        };
        if (role == "ZoneAdmin" && zoneId.HasValue)
            claims.Add(new Claim("zone_id", zoneId.Value.ToString()));

        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(ApiIntegrationTestFactory.JwtSigningKey)),
            SecurityAlgorithms.HmacSha256);
        var expires = now.Add(lifetime ?? TimeSpan.FromMinutes(10));
        var token = new JwtSecurityToken(
            issuer: ApiIntegrationTestFactory.JwtIssuer,
            audience: ApiIntegrationTestFactory.JwtAudience,
            claims: claims,
            notBefore: expires <= now ? expires.AddMinutes(-5) : now.AddMinutes(-1),
            expires: expires,
            signingCredentials: credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public static string TamperSignature(string token)
    {
        var parts = token.Split('.');
        var signature = Base64UrlEncoder.DecodeBytes(parts[2]);
        signature[0] ^= 0xFF;
        parts[2] = Base64UrlEncoder.Encode(signature);
        return string.Join('.', parts);
    }
}
