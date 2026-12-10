using System.Security.Claims;
using MDMS.API.Controllers;
using MDMS.Application.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace MDMS.Tests;

public sealed class AuthControllerTests
{
    [Fact]
    public async Task Login_ReturnsTheServiceResponse()
    {
        var response = new LoginResponse(
            "signed-token",
            DateTimeOffset.UtcNow.AddMinutes(30),
            "EndUser",
            null,
            "Test User");
        var controller = new AuthController(new StubAuthService(
            new LoginResult(LoginResultCode.Success, response)))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        var result = await controller.Login(
            new LoginRequest("user@example.test", "Password123!", "end_user"),
            CancellationToken.None);

        Assert.Same(response, Assert.IsType<OkObjectResult>(result.Result).Value);
    }

    [Fact]
    public async Task Login_ReturnsTheSameProblemDetailsForInvalidCredentials()
    {
        var controller = new AuthController(new StubAuthService(
            new LoginResult(LoginResultCode.InvalidCredentials)))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        var result = await controller.Login(
            new LoginRequest("user@example.test", "wrong", "end_user"),
            CancellationToken.None);

        var problem = Assert.IsType<ProblemDetails>(Assert.IsType<ObjectResult>(result.Result).Value);
        Assert.Equal(StatusCodes.Status401Unauthorized, problem.Status);
        Assert.Equal("Invalid email, password or role", problem.Detail);
        Assert.Equal("Invalid email, password or role", problem.Title);
    }

    [Fact]
    public async Task Login_ReturnsForbiddenProblemForDeactivatedAccount()
    {
        var controller = new AuthController(new StubAuthService(
            new LoginResult(LoginResultCode.AccountDeactivated)))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        var result = await controller.Login(
            new LoginRequest("user@example.test", "correct", "end_user"),
            CancellationToken.None);

        var problem = Assert.IsType<ProblemDetails>(Assert.IsType<ObjectResult>(result.Result).Value);
        Assert.Equal(StatusCodes.Status403Forbidden, problem.Status);
        Assert.Equal("This account has been deactivated.", problem.Detail);
    }

    [Fact]
    public async Task Me_UsesTheSubjectClaimAsTheUserId()
    {
        var expectedUser = new AuthUserDto(
            Guid.NewGuid(),
            "Test User",
            "user@example.test",
            "EndUser",
            null);
        var service = new StubAuthService(
            new LoginResult(LoginResultCode.InvalidCredentials),
            expectedUser);
        var controller = new AuthController(service)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                        [new Claim("sub", expectedUser.Id.ToString())],
                        "test"))
                }
            }
        };

        var result = await controller.Me(CancellationToken.None);

        var response = Assert.IsType<AuthUserResponse>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal(expectedUser.Id, response.Id);
        Assert.Equal(expectedUser.Email, response.Email);
        Assert.Equal(expectedUser.Id, service.RequestedUserId);
    }

    private sealed class StubAuthService(
        LoginResult loginResult,
        AuthUserDto? currentUser = null) : IAuthService
    {
        public Guid? RequestedUserId { get; private set; }

        public Task<LoginResult> LoginAsync(
            string email,
            string password,
            string role,
            bool rememberMe = false,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(loginResult);

        public Task<AuthUserDto?> GetCurrentUserAsync(
            Guid userId,
            CancellationToken cancellationToken = default)
        {
            RequestedUserId = userId;
            return Task.FromResult(currentUser);
        }
    }
}
