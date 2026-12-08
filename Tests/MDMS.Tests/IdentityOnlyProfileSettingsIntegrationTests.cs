using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Xunit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MDMS.Tests;

public sealed class IdentityOnlyProfileSettingsIntegrationTests : IClassFixture<ApiIntegrationTestFactory>
{
    private readonly ApiIntegrationTestFactory factory;

    public IdentityOnlyProfileSettingsIntegrationTests(ApiIntegrationTestFactory factory) => this.factory = factory;

    [Fact]
    public async Task IdentityOnlyEnterpriseAdminCanLoadAndSaveProfilePreferencesAndEnterpriseSettings()
    {
        var userId = await factory.CreateIdentityOnlyEnterpriseAdminAsync($"identity.enterprise.{Guid.NewGuid():N}@example.test");
        using var client = AuthenticatedClient(factory, TestJwtFactory.CreateEnterpriseAdminToken(userId));

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/profile")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/profile", new
        {
            name = "Updated Identity Enterprise",
            email = "identity.enterprise.updated@example.test",
            phone = "+911234567890"
        })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/profile/change-password", new
        {
            currentPassword = ApiIntegrationTestFactory.TestPassword,
            newPassword = "ChangedTest!123"
        })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/settings/notification-preferences?userId={userId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/settings/notification-preferences", new
        {
            emailEnabled = false,
            smsEnabled = true,
            preferences = Array.Empty<object>()
        })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/settings/enterprise")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/settings/enterprise", new
        {
            currency = "INR",
            dataRetentionDays = 365,
            autoLogoutMinutes = 30,
            auditLogRetentionDays = 365,
            timeZone = "Asia/Kolkata",
            defaultLanguage = "en",
            emailNotificationsEnabled = true,
            criticalAlertsEnabled = true,
            weeklyReportsEnabled = false,
            organizationName = "Test MDMS",
            supportEmail = "support@example.test"
        })).StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MDMS.Infrastructure.Persistence.ApplicationDbContext>();
        Assert.True(await db.EnterpriseSettings.AnyAsync());
        Assert.False(await db.DomainUsers.AnyAsync(user => user.Id == userId));
    }

    [Fact]
    public async Task IdentityOnlyZoneAdminCanLoadAndSaveProfilePreferencesAndOwnZoneSettings()
    {
        var zoneId = factory.SeedData.ZoneAId;
        var userId = await factory.CreateIdentityOnlyZoneAdminAsync($"identity.zone.{Guid.NewGuid():N}@example.test", zoneId);
        using var client = AuthenticatedClient(factory, TestJwtFactory.CreateZoneAdminToken(userId, zoneId));

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/profile")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/profile", new
        {
            name = "Updated Identity Zone",
            email = "identity.zone.updated@example.test",
            phone = "+919876543210"
        })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/profile/change-password", new
        {
            currentPassword = ApiIntegrationTestFactory.TestPassword,
            newPassword = "ChangedTest!123"
        })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/settings/notification-preferences?userId={userId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/settings/notification-preferences", new
        {
            emailEnabled = true,
            smsEnabled = false,
            preferences = Array.Empty<object>()
        })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/settings/zone?zoneId={zoneId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"/api/settings/zone?zoneId={zoneId}", new
        {
            zoneId,
            highConsumptionThresholdKwh = 175,
            lowVoltageThresholdVolts = 195,
            highVoltageThresholdVolts = 255,
            emailNotificationsEnabled = true,
            smsNotificationsEnabled = false,
            inAppNotificationsEnabled = true
        })).StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MDMS.Infrastructure.Persistence.ApplicationDbContext>();
        Assert.True(await db.ZoneSettings.AnyAsync(setting => setting.ZoneId == zoneId));
        Assert.False(await db.DomainUsers.AnyAsync(user => user.Id == userId));
    }

    private static HttpClient AuthenticatedClient(ApiIntegrationTestFactory factory, string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
