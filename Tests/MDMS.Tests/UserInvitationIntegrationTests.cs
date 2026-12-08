using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web;
using MDMS.API.Controllers;
using MDMS.Application.Users;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace MDMS.Tests;

public sealed class UserInvitationIntegrationTests : IClassFixture<ApiIntegrationTestFactory>
{
    private readonly ApiIntegrationTestFactory _factory;

    public UserInvitationIntegrationTests(ApiIntegrationTestFactory factory) => _factory = factory;

    [Fact]
    public async Task AdminsCanInviteOnlyAuthorizedRolesAndInviteTokenSetsPasswordOnce()
    {
        var enterpriseToken = TestJwtFactory.CreateEnterpriseAdminToken(_factory.SeedData.EnterpriseAdminId);
        var zoneAdminToken = TestJwtFactory.CreateZoneAdminToken(
            _factory.SeedData.ZoneAdminAId,
            _factory.SeedData.ZoneAId);

        var zoneAdminInvite = await CreateUserAsync(
            enterpriseToken,
            $"zone.admin.{Guid.NewGuid():N}@example.test",
            "ZoneAdmin",
            _factory.SeedData.ZoneBId);
        Assert.Equal(HttpStatusCode.Created, zoneAdminInvite.StatusCode);

        var email = $"new.user.{Guid.NewGuid():N}@example.test";
        var endUserInvite = await CreateUserAsync(
            enterpriseToken,
            email,
            "EndUser",
            _factory.SeedData.ZoneAId);
        Assert.Equal(HttpStatusCode.Created, endUserInvite.StatusCode);
        var created = await endUserInvite.Content.ReadFromJsonAsync<CreatedUserDto>();
        Assert.NotNull(created);

        var ownZoneInvite = await CreateUserAsync(
            zoneAdminToken,
            $"zone.user.{Guid.NewGuid():N}@example.test",
            "EndUser",
            _factory.SeedData.ZoneAId);
        Assert.Equal(HttpStatusCode.Created, ownZoneInvite.StatusCode);

        var otherZoneInvite = await CreateUserAsync(
            zoneAdminToken,
            $"other.zone.{Guid.NewGuid():N}@example.test",
            "EndUser",
            _factory.SeedData.ZoneBId);
        Assert.Equal(HttpStatusCode.Forbidden, otherZoneInvite.StatusCode);

        var forbiddenRole = await CreateUserAsync(
            zoneAdminToken,
            $"zone.admin.denied.{Guid.NewGuid():N}@example.test",
            "ZoneAdmin",
            _factory.SeedData.ZoneAId);
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenRole.StatusCode);

        var enterpriseRole = await CreateUserAsync(
            enterpriseToken,
            $"enterprise.denied.{Guid.NewGuid():N}@example.test",
            "EnterpriseAdmin",
            _factory.SeedData.ZoneAId);
        Assert.Equal(HttpStatusCode.BadRequest, enterpriseRole.StatusCode);

        var duplicateEmail = await CreateUserAsync(
            enterpriseToken,
            "CUSTOMER.A1@TEST.EXAMPLE",
            "EndUser",
            _factory.SeedData.ZoneAId);
        Assert.Equal(HttpStatusCode.Conflict, duplicateEmail.StatusCode);

        var inviteEmail = await WaitForEmailAsync(email);
        Assert.Contains("invited you to create your MDMS account", inviteEmail.HtmlBody);
        Assert.Contains("expires in 48 hours", inviteEmail.HtmlBody);
        Assert.Contains("ignore this email", inviteEmail.HtmlBody);
        var match = Regex.Match(HttpUtility.HtmlDecode(inviteEmail.HtmlBody), @"reset-password\?token=([^\""&]+)");
        Assert.True(match.Success, "The invitation email did not contain a password setup link.");
        var rawToken = Uri.UnescapeDataString(match.Groups[1].Value);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var stored = await db.PasswordResetTokens.SingleAsync(token => token.UserId == created.Id);
            Assert.Equal(
                Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken))),
                stored.TokenHash);
            Assert.Equal(TimeSpan.FromHours(48), stored.ExpiresAt - stored.CreatedAt);
            var identityUser = await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>()
                .FindByIdAsync(created.Id.ToString());
            Assert.NotNull(identityUser);
            Assert.Null(identityUser.PasswordHash);
            Assert.True(identityUser.IsActive);
        }

        const string password = "InvitePassword!123";
        var setPassword = await _factory.Client.PostAsJsonAsync(
            "/api/auth/reset-password",
            new ResetPasswordRequest(rawToken, password));
        Assert.Equal(HttpStatusCode.OK, setPassword.StatusCode);

        var login = await _factory.Client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(email, password, "EndUser"));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var wrongRoleLogin = await _factory.Client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(email, password, "ZoneAdmin"));
        Assert.Equal(HttpStatusCode.Unauthorized, wrongRoleLogin.StatusCode);

        var reuseToken = await _factory.Client.PostAsJsonAsync(
            "/api/auth/reset-password",
            new ResetPasswordRequest(rawToken, password));
        Assert.Equal(HttpStatusCode.BadRequest, reuseToken.StatusCode);
    }

    private async Task<HttpResponseMessage> CreateUserAsync(
        string jwt,
        string email,
        string role,
        Guid zoneId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/users")
        {
            Content = JsonContent.Create(new { name = "Invited account", email, role, zoneId })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return await _factory.Client.SendAsync(request);
    }

    private async Task<RecordedIntegrationEmail> WaitForEmailAsync(string email)
    {
        var timeout = DateTimeOffset.UtcNow.AddSeconds(5);
        while (DateTimeOffset.UtcNow < timeout)
        {
            var message = _factory.EmailSender.Messages.LastOrDefault(candidate =>
                candidate.To.Equals(email, StringComparison.OrdinalIgnoreCase));
            if (message is not null)
                return message;
            await Task.Delay(20);
        }

        throw new Xunit.Sdk.XunitException($"No invitation email was sent to {email}.");
    }
}
