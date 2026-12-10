using MDMS.Application.Customers;
using MDMS.Domain.Enums;

namespace MDMS.Application.Customers;

public sealed record CreateCustomerCommand(
    string Name,
    string Email,
    string Phone,
    Guid? ZoneId = null,
    string? MeterNumber = null,
    TariffCategory? TariffCategory = null);

public enum CustomerCreateOutcome
{
    Success,
    Forbidden,
    ValidationError,
    EmailAlreadyInUse,
    MeterNumberConflict
}

public sealed record CustomerCreateResult(
    CustomerCreateOutcome Outcome,
    CustomerDetailsDto? Customer = null,
    string? ErrorMessage = null,
    IReadOnlyDictionary<string, string[]>? FieldErrors = null);

public interface ICustomerService
{
    Task<CustomerCreateResult> CreateAsync(
        CreateCustomerCommand command,
        CancellationToken cancellationToken = default);
}
