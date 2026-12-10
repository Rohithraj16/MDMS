using MDMS.Domain.Enums;

namespace MDMS.Application.Payments;

public enum PaymentSimulationMode
{
    Default,
    Success,
    Failure
}

public interface IPaymentGateway
{
    Task<MockGatewayResult> ProcessAsync(PaymentMethod method, CancellationToken cancellationToken = default);

    Task<MockGatewayResult> ProcessAsync(
        PaymentMethod method,
        PaymentSimulationMode simulationMode,
        CancellationToken cancellationToken = default) =>
        ProcessAsync(method, cancellationToken);
}

public sealed record MockGatewayResult(bool Succeeded, string TransactionId);
