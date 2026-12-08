using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MDMS.Tests;

public sealed class ZoneCreationIdentityIntegrationTests : IClassFixture<ApiIntegrationTestFactory>
{
    private readonly ApiIntegrationTestFactory _factory;

    public ZoneCreationIdentityIntegrationTests(ApiIntegrationTestFactory factory) => _factory = factory;

    [Fact]
    public async Task IdentityOnlyEnterpriseAdminCanCreateZonesWithAndWithoutAnInvitedAdmin()
    {
        var actorEmail = $"identity.only.{Guid.NewGuid():N}@example.test";
        var actorId = await _factory.CreateIdentityOnlyEnterpriseAdminAsync(actorEmail);
        var token = TestJwtFactory.CreateEnterpriseAdminToken(actorId);

        var withoutAdmin = await CreateZoneAsync(token, $"Zone {Guid.NewGuid():N}", null);
        Assert.Equal(HttpStatusCode.Created, withoutAdmin.StatusCode);
        var zoneWithoutAdmin = await withoutAdmin.Content.ReadFromJsonAsync<CreatedZoneResponse>();
        Assert.NotNull(zoneWithoutAdmin);

        var inviteEmail = $"zone.admin.{Guid.NewGuid():N}@example.test";
        var withAdmin = await CreateZoneAsync(token, $"Zone {Guid.NewGuid():N}", new
        {
            fullName = "Invited Zone Admin",
            email = inviteEmail,
            phoneNumber = "+15551234567"
        });
        Assert.Equal(HttpStatusCode.Created, withAdmin.StatusCode);
        var createdZone = await withAdmin.Content.ReadFromJsonAsync<CreatedZoneResponse>();
        Assert.NotNull(createdZone);
        Assert.NotNull(createdZone.AdminUserId);

        var invitation = await WaitForEmailAsync(inviteEmail);
        Assert.Contains("Identity Only Enterprise Admin invited you", invitation.HtmlBody);
        Assert.Contains("expires in 48 hours", invitation.HtmlBody);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.False(await db.DomainUsers.AnyAsync(user => user.Id == actorId));
            Assert.False(await db.DomainUsers.AnyAsync(user => user.Id == createdZone.AdminUserId));
            var identityAdmin = await db.Users.SingleAsync(user => user.Id == createdZone.AdminUserId);
            Assert.Null(identityAdmin.PasswordHash);
            Assert.Equal(createdZone.Id, identityAdmin.ZoneId);
            Assert.Equal(3, await db.AuditLogs.CountAsync(audit => audit.UserId == actorId));
            Assert.True(await db.ZoneSettings.AnyAsync(setting => setting.ZoneId == zoneWithoutAdmin.Id));
            Assert.True(await db.ZoneSettings.AnyAsync(setting => setting.ZoneId == createdZone.Id));
            Assert.Contains(await db.AuditLogs.Where(audit => audit.UserId == actorId)
                    .Select(audit => audit.Action).ToListAsync(), action => action == "Zone.Created");
            Assert.Contains(await db.AuditLogs.Where(audit => audit.UserId == actorId)
                    .Select(audit => audit.Resource).ToListAsync(), resource => resource == $"User:{createdZone.AdminUserId}");
        }
    }

    [Fact]
    public async Task ZoneCreateReturnsClientErrorsForDuplicateEmailAndInvalidPhoneWithoutPartialZones()
    {
        var actorId = await _factory.CreateIdentityOnlyEnterpriseAdminAsync($"identity.only.{Guid.NewGuid():N}@example.test");
        var token = TestJwtFactory.CreateEnterpriseAdminToken(actorId);
        var adminEmail = $"duplicate.{Guid.NewGuid():N}@example.test";
        var first = await CreateZoneAsync(token, $"Zone {Guid.NewGuid():N}", new
        {
            fullName = "First Admin",
            email = adminEmail,
            phoneNumber = "+15551234567"
        });
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        var duplicate = await CreateZoneAsync(token, $"Zone {Guid.NewGuid():N}", new
        {
            fullName = "Duplicate Admin",
            email = adminEmail.ToUpperInvariant(),
            phoneNumber = "+15551234567"
        });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        var invalidPhone = await CreateZoneAsync(token, $"Zone {Guid.NewGuid():N}", new
        {
            fullName = "Invalid Phone Admin",
            email = $"invalid.phone.{Guid.NewGuid():N}@example.test",
            phoneNumber = "not-a-phone"
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalidPhone.StatusCode);
    }

    private async Task<HttpResponseMessage> CreateZoneAsync(string token, string name, object? admin)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/zones")
        {
            Content = JsonContent.Create(new
            {
                name,
                location = "Integration test district",
                pincode = "900001",
                latitude = 1.25m,
                longitude = 2.5m,
                description = (string?)null,
                admin
            })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await _factory.Client.SendAsync(request);
    }

    private async Task<RecordedIntegrationEmail> WaitForEmailAsync(string email)
    {
        var until = DateTimeOffset.UtcNow.AddSeconds(5);
        while (DateTimeOffset.UtcNow < until)
        {
            var message = _factory.EmailSender.Messages.LastOrDefault(item =>
                item.To.Equals(email, StringComparison.OrdinalIgnoreCase));
            if (message is not null) return message;
            await Task.Delay(20);
        }
        throw new Xunit.Sdk.XunitException($"No invitation was queued for {email}.");
    }

    private sealed record CreatedZoneResponse(Guid Id, Guid? AdminUserId);
}
