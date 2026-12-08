using MDMS.API.Controllers;
using MDMS.API.Security;
using MDMS.Application.Accounts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Xunit;

namespace MDMS.Tests;

public sealed class PasswordResetControllerTests
{
    [Theory]
    [InlineData("known@example.test")]
    [InlineData("missing@example.test")]
    public async Task ForgotPasswordAlwaysReturnsTheSameGenericMessage(string email)
    {
        var service = new StubPasswordWorkflowService();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var controller = new PasswordResetController(service, new PasswordRecoveryEmailRateLimiter(cache));

        var action = await controller.ForgotPassword(
            new ForgotPasswordRequest(email),
            CancellationToken.None);

        var response = Assert.IsType<ForgotPasswordResponse>(Assert.IsType<OkObjectResult>(action.Result).Value);
        Assert.Equal("If an account exists for this email, a reset link has been sent.", response.Message);
        Assert.Equal(email, service.LastRequestedEmail);
    }

    private sealed class StubPasswordWorkflowService : IPasswordWorkflowService
    {
        public string? LastRequestedEmail { get; private set; }

        public Task RequestPasswordResetAsync(string email, CancellationToken cancellationToken = default)
        {
            LastRequestedEmail = email;
            return Task.CompletedTask;
        }

        public Task<PasswordWorkflowResult> ResetPasswordAsync(
            string token, string newPassword, CancellationToken cancellationToken = default) =>
            Task.FromResult(new PasswordWorkflowResult(PasswordWorkflowStatus.Success, []));

        public Task SendAccountSetupLinkAsync(Guid userId, CancellationToken cancellationToken = default, string? invitedBy = null) =>
            Task.CompletedTask;

        public Task<PreparedAccountSetupInvite> PrepareAccountSetupInviteAsync(
            Guid userId, string? invitedBy = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(new PreparedAccountSetupInvite("test@example.test", "invite", "body"));

        public Task QueueAccountSetupInviteAsync(
            PreparedAccountSetupInvite invitation, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<PasswordWorkflowResult> CompleteAccountSetupAsync(
            string email, string encodedToken, string newPassword, CancellationToken cancellationToken = default) =>
            Task.FromResult(new PasswordWorkflowResult(PasswordWorkflowStatus.Success, []));

        public Task<PasswordWorkflowResult> ChangePasswordAsync(
            Guid userId, string currentPassword, string newPassword, CancellationToken cancellationToken = default) =>
            Task.FromResult(new PasswordWorkflowResult(PasswordWorkflowStatus.Success, []));
    }
}
