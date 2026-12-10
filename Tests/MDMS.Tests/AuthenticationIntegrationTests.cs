using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MDMS.API.Controllers;
using MDMS.API.Middleware;
using MDMS.Application.Authentication;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Accounts;
using MDMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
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
    public async Task Login_SucceedsForEachRoleAndSetsHttpOnlyCookie()
    {
        using var endUserClient = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            HandleCookies = true
        });

        var endUserLogin = await endUserClient.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("customer.a1@test.example", ApiIntegrationTestFactory.TestPassword, "end_user"));
        Assert.Equal(HttpStatusCode.OK, endUserLogin.StatusCode);
        var endUserBody = await endUserLogin.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.Equal("EndUser", endUserBody?.Role);
        Assert.True(endUserLogin.Headers.TryGetValues("Set-Cookie", out var setCookies));
        Assert.Contains(setCookies, header => header.Contains($"{AuthCookieNames.SessionCookie}=") && header.Contains("httponly", StringComparison.OrdinalIgnoreCase));

        // Cookie-authenticated GET /api/auth/me succeeds without Authorization header
        var meResponse = await endUserClient.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);

        // Cookie-authenticated mutation without CSRF header is blocked (403), and succeeds with CSRF token
        var logoutWithoutCsrf = await endUserClient.PostAsync("/api/auth/logout", null);
        Assert.Equal(HttpStatusCode.Forbidden, logoutWithoutCsrf.StatusCode);

        var csrfResponse = await endUserClient.GetFromJsonAsync<CsrfTokenResponse>("/api/auth/csrf");
        Assert.NotNull(csrfResponse);
        Assert.False(string.IsNullOrWhiteSpace(csrfResponse.CsrfToken));
        using var logoutRequest = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        logoutRequest.Headers.Add(AuthCookieNames.CsrfHeader, csrfResponse.CsrfToken);
        var logoutWithCsrf = await endUserClient.SendAsync(logoutRequest);
        Assert.Equal(HttpStatusCode.NoContent, logoutWithCsrf.StatusCode);

        var zoneLogin = await _factory.Client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("admin.a@test.example", ApiIntegrationTestFactory.TestPassword, "zone_admin"));
        Assert.Equal(HttpStatusCode.OK, zoneLogin.StatusCode);
        var zoneBody = await zoneLogin.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.Equal("ZoneAdmin", zoneBody?.Role);
        Assert.Equal(_factory.SeedData.ZoneAId, zoneBody?.ZoneId);

        var enterpriseLogin = await _factory.Client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("enterprise@test.example", ApiIntegrationTestFactory.TestPassword, "enterprise_admin", RememberMe: true));
        Assert.Equal(HttpStatusCode.OK, enterpriseLogin.StatusCode);
        var enterpriseBody = await enterpriseLogin.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.Equal("Enterprise", enterpriseBody?.Role);
        Assert.True(enterpriseLogin.Headers.TryGetValues("Set-Cookie", out var enterpriseCookies));
        Assert.Contains(enterpriseCookies, header => header.Contains($"{AuthCookieNames.SessionCookie}=") && header.Contains("expires=", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Login_UnknownEmailWrongPasswordAndWrongRoleReturnSameMessage()
    {
        var wrongPassword = await _factory.Client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("enterprise@test.example", "WrongPassword!123", "enterprise_admin"));
        var unknownEmail = await _factory.Client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("unknown@test.example", "WrongPassword!123", "enterprise_admin"));
        var wrongRole = await _factory.Client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("enterprise@test.example", ApiIntegrationTestFactory.TestPassword, "end_user"));

        var wrongProblem = await wrongPassword.Content.ReadFromJsonAsync<ProblemDetails>();
        var unknownProblem = await unknownEmail.Content.ReadFromJsonAsync<ProblemDetails>();
        var wrongRoleProblem = await wrongRole.Content.ReadFromJsonAsync<ProblemDetails>();

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongRole.StatusCode);
        Assert.Equal("Invalid email, password or role", wrongProblem?.Detail);
        Assert.Equal(wrongProblem?.Detail, unknownProblem?.Detail);
        Assert.Equal(wrongProblem?.Detail, wrongRoleProblem?.Detail);
    }

    [Fact]
    public async Task ForgotPassword_AlwaysReturnsGenericMessageForExistingAndMissingEmails()
    {
        var existingResponse = await _factory.Client.PostAsJsonAsync(
            "/api/auth/forgot-password",
            new ForgotPasswordRequest("customer.a2@test.example"));
        var missingResponse = await _factory.Client.PostAsJsonAsync(
            "/api/auth/forgot-password",
            new ForgotPasswordRequest("nonexistent.user@test.example"));

        Assert.Equal(HttpStatusCode.OK, existingResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, missingResponse.StatusCode);

        var existingBody = await existingResponse.Content.ReadFromJsonAsync<ForgotPasswordResponse>();
        var missingBody = await missingResponse.Content.ReadFromJsonAsync<ForgotPasswordResponse>();
        Assert.Equal("If an account exists for this email, a reset link has been sent.", existingBody?.Message);
        Assert.Equal(existingBody?.Message, missingBody?.Message);
    }

    [Fact]
    public async Task PasswordResetToken_ResetsPasswordInvalidatesPriorSessionsAndCannotBeUsedTwice()
    {
        var email = "reset.flow.test@example.test";
        var userId = await _factory.CreateAdditionalEndUserAsync(email, _factory.SeedData.ZoneAId);

        // Sign in first to obtain a valid session token
        var loginResponse = await _factory.Client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(email, ApiIntegrationTestFactory.TestPassword, "end_user"));
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);
        var loginBody = await loginResponse.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(loginBody);

        // Token works before password reset
        var meBefore = await GetWithTokenAsync("/api/auth/me", loginBody.Token);
        Assert.Equal(HttpStatusCode.OK, meBefore.StatusCode);

        // Insert a known SHA-256 hashed reset token in PasswordResetTokens
        var rawToken = "integration-raw-reset-token-1234567890";
        var tokenHash = IdentityPasswordWorkflowService.ComputeTokenHash(rawToken);
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            dbContext.PasswordResetTokens.Add(new MDMS.Domain.Entities.PasswordResetToken
            {
                UserId = userId,
                TokenHash = tokenHash,
                CreatedAt = DateTimeOffset.UtcNow,
                ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(30)
            });
            await dbContext.SaveChangesAsync();
        }

        // Validate token endpoint confirms valid token
        var validateValid = await _factory.Client.PostAsJsonAsync(
            "/api/auth/validate-reset-token",
            new ValidateResetTokenRequest(rawToken));
        Assert.Equal(HttpStatusCode.OK, validateValid.StatusCode);

        // Reset password
        var request = new ResetPasswordRequest(rawToken, "NewPassword!456");
        var firstResponse = await _factory.Client.PostAsJsonAsync("/api/auth/reset-password", request);
        Assert.True(firstResponse.StatusCode == HttpStatusCode.OK, await firstResponse.Content.ReadAsStringAsync());

        // Prior JWT issued before reset is now invalidated
        var meAfter = await GetWithTokenAsync("/api/auth/me", loginBody.Token);
        Assert.Equal(HttpStatusCode.Unauthorized, meAfter.StatusCode);

        // Reusing same token fails
        var secondResponse = await _factory.Client.PostAsJsonAsync("/api/auth/reset-password", request);
        Assert.Equal(HttpStatusCode.BadRequest, secondResponse.StatusCode);

        // Expired token also fails
        var expiredRawToken = "expired-raw-reset-token-1234567890";
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            dbContext.PasswordResetTokens.Add(new MDMS.Domain.Entities.PasswordResetToken
            {
                UserId = userId,
                TokenHash = IdentityPasswordWorkflowService.ComputeTokenHash(expiredRawToken),
                CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-45),
                ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-15)
            });
            await dbContext.SaveChangesAsync();
        }
        var expiredResponse = await _factory.Client.PostAsJsonAsync(
            "/api/auth/reset-password",
            new ResetPasswordRequest(expiredRawToken, "AnotherPass!789"));
        Assert.Equal(HttpStatusCode.BadRequest, expiredResponse.StatusCode);

        // Unknown token returns same generic error
        var unknownTokenResponse = await _factory.Client.PostAsJsonAsync(
            "/api/auth/reset-password",
            new ResetPasswordRequest("unknown-raw-reset-token-9999999999", "AnotherPass!789"));
        Assert.Equal(HttpStatusCode.BadRequest, unknownTokenResponse.StatusCode);
        var expiredProblem = await expiredResponse.Content.ReadFromJsonAsync<ProblemDetails>();
        var unknownProblem = await unknownTokenResponse.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Equal(expiredProblem?.Detail, unknownProblem?.Detail);

        // Login with new password succeeds
        var reloginResponse = await _factory.Client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(email, "NewPassword!456", "end_user"));
        Assert.Equal(HttpStatusCode.OK, reloginResponse.StatusCode);
    }

    [Fact]
    public async Task AnonymousAuthEndpoints_SucceedWithAndWithoutCsrfToken_EvenWithStaleSessionCookie()
    {
        var email = "csrf.auth.flow@example.test";
        var userId = await _factory.CreateAdditionalEndUserAsync(email, _factory.SeedData.ZoneAId);

        using var cookieClient = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            HandleCookies = true
        });

        // 1. Without any CSRF token or cookies: forgot-password, login, reset-password succeed
        var forgotWithoutCsrf = await _factory.Client.PostAsJsonAsync(
            "/api/auth/forgot-password",
            new ForgotPasswordRequest(email));
        Assert.Equal(HttpStatusCode.OK, forgotWithoutCsrf.StatusCode);

        var loginWithoutCsrf = await _factory.Client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(email, ApiIntegrationTestFactory.TestPassword, "end_user"));
        Assert.Equal(HttpStatusCode.OK, loginWithoutCsrf.StatusCode);

        var rawTokenNoCsrf = "csrf-test-raw-token-no-header-123456";
        await InsertResetTokenAsync(userId, rawTokenNoCsrf);
        var resetWithoutCsrf = await _factory.Client.PostAsJsonAsync(
            "/api/auth/reset-password",
            new ResetPasswordRequest(rawTokenNoCsrf, "NewPassword!789"));
        Assert.Equal(HttpStatusCode.OK, resetWithoutCsrf.StatusCode);

        // 2. Seed a session cookie in cookieClient (e.g., an active or stale mdms_auth cookie),
        //    and verify unauthenticated endpoints still succeed both WITHOUT and WITH CSRF token.
        var initialLogin = await cookieClient.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(email, "NewPassword!789", "end_user"));
        Assert.Equal(HttpStatusCode.OK, initialLogin.StatusCode);

        var forgotWithCookieNoCsrf = await cookieClient.PostAsJsonAsync(
            "/api/auth/forgot-password",
            new ForgotPasswordRequest(email));
        Assert.Equal(HttpStatusCode.OK, forgotWithCookieNoCsrf.StatusCode);

        // Fetch CSRF token and explicitly send X-CSRF-TOKEN on forgot-password, reset-password, and login
        var csrf = await cookieClient.GetFromJsonAsync<CsrfTokenResponse>("/api/auth/csrf");
        Assert.NotNull(csrf);
        Assert.False(string.IsNullOrWhiteSpace(csrf.CsrfToken));

        using (var forgotWithCsrf = new HttpRequestMessage(HttpMethod.Post, "/api/auth/forgot-password"))
        {
            forgotWithCsrf.Headers.Add(AuthCookieNames.CsrfHeader, csrf.CsrfToken);
            forgotWithCsrf.Content = JsonContent.Create(new ForgotPasswordRequest(email));
            var response = await cookieClient.SendAsync(forgotWithCsrf);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        var rawTokenWithCsrf = "csrf-test-raw-token-with-header-123456";
        await InsertResetTokenAsync(userId, rawTokenWithCsrf);
        using (var resetWithCsrf = new HttpRequestMessage(HttpMethod.Post, "/api/auth/reset-password"))
        {
            resetWithCsrf.Headers.Add(AuthCookieNames.CsrfHeader, csrf.CsrfToken);
            resetWithCsrf.Content = JsonContent.Create(new ResetPasswordRequest(rawTokenWithCsrf, "ResetPassword!123"));
            var response = await cookieClient.SendAsync(resetWithCsrf);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        // Even with stale mdms_auth + stale X-CSRF-TOKEN after password reset, login still succeeds
        using (var loginWithStaleCsrf = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login"))
        {
            loginWithStaleCsrf.Headers.Add(AuthCookieNames.CsrfHeader, "stale-invalid-csrf-token");
            loginWithStaleCsrf.Content = JsonContent.Create(new LoginRequest(email, "ResetPassword!123", "end_user"));
            var response = await cookieClient.SendAsync(loginWithStaleCsrf);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    [Fact]
    public async Task CookieAuthenticatedMutation_EnforcesCsrf_WhileBearerRequestsAreExempt()
    {
        using var cookieClient = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            HandleCookies = true
        });

        var loginResponse = await cookieClient.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("customer.a1@test.example", ApiIntegrationTestFactory.TestPassword, "end_user"));
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);
        var loginBody = await loginResponse.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(loginBody);

        // Cookie-authenticated mutation without X-CSRF-TOKEN is rejected with 403
        var ticketWithoutCsrf = await cookieClient.PostAsJsonAsync(
            "/api/support-tickets",
            new { Category = SupportTicketCategory.Meter, Subject = "Meter display issue", Description = "Checking CSRF enforcement." });
        Assert.Equal(HttpStatusCode.Forbidden, ticketWithoutCsrf.StatusCode);
        var problem = await ticketWithoutCsrf.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Equal("Invalid or missing CSRF token.", problem?.Detail);

        // Fetch CSRF token bound to the authenticated session and retry -> succeeds
        var csrf = await cookieClient.GetFromJsonAsync<CsrfTokenResponse>("/api/auth/csrf");
        Assert.NotNull(csrf);
        using (var ticketWithCsrf = new HttpRequestMessage(HttpMethod.Post, "/api/support-tickets"))
        {
            ticketWithCsrf.Headers.Add(AuthCookieNames.CsrfHeader, csrf.CsrfToken);
            ticketWithCsrf.Content = JsonContent.Create(new
            {
                Category = SupportTicketCategory.Meter,
                Subject = "Meter display issue",
                Description = "Checking CSRF enforcement with valid token."
            });
            var response = await cookieClient.SendAsync(ticketWithCsrf);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }

        // JWT Bearer-authenticated request is exempt from CSRF even when mdms_auth cookie is present
        using (var bearerRequest = new HttpRequestMessage(HttpMethod.Post, "/api/support-tickets"))
        {
            bearerRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", loginBody.Token);
            bearerRequest.Content = JsonContent.Create(new
            {
                Category = SupportTicketCategory.Meter,
                Subject = "Bearer exemption test",
                Description = "Bearer requests do not require CSRF tokens."
            });
            var response = await cookieClient.SendAsync(bearerRequest);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }
    }

    [Fact]
    public async Task Cors_AllowsFrontendOriginCredentialsAndCsrfHeader()
    {
        using var preflight = new HttpRequestMessage(HttpMethod.Options, "/api/auth/forgot-password");
        preflight.Headers.Add("Origin", "http://localhost:5173");
        preflight.Headers.Add("Access-Control-Request-Method", "POST");
        preflight.Headers.Add("Access-Control-Request-Headers", "content-type,x-csrf-token");

        var preflightResponse = await _factory.Client.SendAsync(preflight);
        Assert.Equal(HttpStatusCode.NoContent, preflightResponse.StatusCode);
        Assert.Equal("http://localhost:5173", preflightResponse.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.Equal("true", preflightResponse.Headers.GetValues("Access-Control-Allow-Credentials").Single());
        var allowedHeaders = string.Join(",", preflightResponse.Headers.GetValues("Access-Control-Allow-Headers"));
        Assert.Contains("x-csrf-token", allowedHeaders, StringComparison.OrdinalIgnoreCase);

        using var csrfGet = new HttpRequestMessage(HttpMethod.Get, "/api/auth/csrf");
        csrfGet.Headers.Add("Origin", "http://localhost:5173");
        var csrfResponse = await _factory.Client.SendAsync(csrfGet);
        Assert.Equal(HttpStatusCode.OK, csrfResponse.StatusCode);
        Assert.Equal("http://localhost:5173", csrfResponse.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.Equal("true", csrfResponse.Headers.GetValues("Access-Control-Allow-Credentials").Single());
    }

    private async Task InsertResetTokenAsync(Guid userId, string rawToken)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        dbContext.PasswordResetTokens.Add(new MDMS.Domain.Entities.PasswordResetToken
        {
            UserId = userId,
            TokenHash = IdentityPasswordWorkflowService.ComputeTokenHash(rawToken),
            CreatedAt = DateTimeOffset.UtcNow,
            ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(30)
        });
        await dbContext.SaveChangesAsync();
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
