using MDMS.Application.Payments;
using MDMS.Domain.Enums;

namespace MDMS.Infrastructure.Payments;

public sealed class MockPaymentGateway(TimeProvider timeProvider) : IPaymentGateway
{
    public Task<MockGatewayResult> ProcessAsync(PaymentMethod method, CancellationToken cancellationToken = default) =>
        ProcessAsync(method, PaymentSimulationMode.Default, cancellationToken);

    public async Task<MockGatewayResult> ProcessAsync(
        PaymentMethod method,
        PaymentSimulationMode simulationMode,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(method))
            throw new ArgumentOutOfRangeException(nameof(method));

        await Task.Delay(TimeSpan.FromMilliseconds(250), timeProvider, cancellationToken);
        var succeeded = simulationMode switch
        {
            PaymentSimulationMode.Failure => false,
            _ => true
        };

        return new MockGatewayResult(
            succeeded,
            $"MDMS-{Guid.NewGuid():N}".ToUpperInvariant());
    }
}
