using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using MDMS.API.Controllers;
using MDMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace MDMS.Tests;

public sealed class AuthenticationIntegrationTests : IClassFixture<ApiIntegrationTestFactory>
{
    private readonly ApiIntegrationTestFactory _factory;

    public AuthenticationIntegrationTests(ApiIntegrationTestFactory factory) => _factory = factory;

    [Fact]
    public async Task ProtectedEndpoint_WithoutToken_Returns401()
    {
        var response = await _factory.Client.GetAsync("/api/settings/enterprise");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task ProtectedEndpoint_WithExpiredToken_Returns401()
    {
        var token = TestJwtFactory.CreateEnterpriseAdminToken(
            _factory.SeedData.EnterpriseAdminId,
            lifetime: TimeSpan.FromMinutes(-2));

        var response = await GetWithTokenAsync("/api/settings/enterprise", token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ProtectedEndpoint_WithMalformedToken_Returns401()
    {
        var response = await GetWithTokenAsync("/api/settings/enterprise", "not-a-valid-jwt");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ProtectedEndpoint_WithTamperedSignature_Returns401()
    {
        var token = TestJwtFactory.CreateEnterpriseAdminToken(_factory.SeedData.EnterpriseAdminId);

        var response = await GetWithTokenAsync(
            "/api/settings/enterprise",
            TestJwtFactory.TamperSignature(token));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task EnterpriseEndpoint_WithEndUserToken_Returns403()
    {
        var token = TestJwtFactory.CreateEndUserToken(_factory.SeedData.CustomerA1Id);

        var response = await GetWithTokenAsync("/api/settings/enterprise", token);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ZoneAdmin_CannotAccessCustomerOrMeterInAnotherZone()
    {
        var token = TestJwtFactory.CreateZoneAdminToken(
            _factory.SeedData.ZoneAdminAId,
            _factory.SeedData.ZoneAId);

        var customerResponse = await GetWithTokenAsync(
            $"/api/customers/{_factory.SeedData.CustomerB1Id}",
            token);
        var meterResponse = await GetWithTokenAsync(
            $"/api/meters/{_factory.SeedData.MeterB1Id}",
            token);

        AssertForbiddenOrNotFound(customerResponse.StatusCode);
        AssertForbiddenOrNotFound(meterResponse.StatusCode);
    }

    [Fact]
    public async Task EndUser_CannotAccessAnotherCustomersDataByChangingId()
    {
        var token = TestJwtFactory.CreateEndUserToken(_factory.SeedData.CustomerA1Id);

        var customerResponse = await GetWithTokenAsync(
            $"/api/customers/{_factory.SeedData.CustomerA2Id}",
            token);
        var meterResponse = await GetWithTokenAsync(
            $"/api/meters/{_factory.SeedData.MeterA2Id}",
            token);

        AssertForbiddenOrNotFound(customerResponse.StatusCode);
        AssertForbiddenOrNotFound(meterResponse.StatusCode);
    }

    [Fact]
    public async Task DeactivatedUser_OldTokenReturns401()
    {
        var userId = await _factory.CreateAdditionalEndUserAsync(
            "deactivation.test@example.test",
            _factory.SeedData.ZoneAId);
        var oldToken = TestJwtFactory.CreateEndUserToken(userId);
        await _factory.DeactivateIdentityUserAsync(userId);

        var response = await GetWithTokenAsync("/api/auth/me", oldToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_UnknownEmailAndWrongPasswordReturnSameMessage()
    {
        var wrongPassword = await _factory.Client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("enterprise@test.example", "WrongPassword!123"));
        var unknownEmail = await _factory.Client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("unknown@test.example", "WrongPassword!123"));

        var wrongProblem = await wrongPassword.Content.ReadFromJsonAsync<ProblemDetails>();
        var unknownProblem = await unknownEmail.Content.ReadFromJsonAsync<ProblemDetails>();

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);
        Assert.Equal("Invalid email, password or role", wrongProblem?.Detail);
        Assert.Equal(wrongProblem?.Detail, unknownProblem?.Detail);
    }

    [Fact]
    public async Task PasswordResetToken_CannotBeUsedTwice()
    {
        var userId = await _factory.CreateAdditionalEndUserAsync(
            "reset.test@example.test",
            _factory.SeedData.ZoneAId);
        const string resetToken = "integration-reset-token";
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            dbContext.PasswordResetTokens.Add(new MDMS.Domain.Entities.PasswordResetToken
            {
                UserId = userId,
                TokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(resetToken))),
                CreatedAt = DateTimeOffset.UtcNow,
                ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(30)
            });
            await dbContext.SaveChangesAsync();
        }

        var request = new ResetPasswordRequest(
            resetToken,
            "NewPassword!456");
        var firstResponse = await _factory.Client.PostAsJsonAsync("/api/auth/reset-password", request);
        var secondResponse = await _factory.Client.PostAsJsonAsync("/api/auth/reset-password", request);

        Assert.True(
            firstResponse.StatusCode == HttpStatusCode.OK,
            await firstResponse.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, secondResponse.StatusCode);
    }

    private async Task<HttpResponseMessage> GetWithTokenAsync(string path, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await _factory.Client.SendAsync(request);
    }

    private static void AssertForbiddenOrNotFound(HttpStatusCode statusCode)
    {
        Assert.True(
            statusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound,
            $"Expected 403 or 404 but received {(int)statusCode}.");
    }
}
