using MDMS.Application.Alerts;

namespace MDMS.Application.Meters;

public interface IReadingIngestionService
{
    Task<ReadingIngestionResult> AddAsync(Guid meterId, decimal value, DateTimeOffset timestamp, Guid? actorUserId, CancellationToken cancellationToken = default);
    Task<int> CheckInactiveMetersAsync(CancellationToken cancellationToken = default);
}

public sealed record ReadingIngestionResult(MeterReadingDto Reading, IReadOnlyList<AlertDto> AlertsCreated);
