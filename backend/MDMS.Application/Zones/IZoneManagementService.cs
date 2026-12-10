namespace MDMS.Application.Zones;

public interface IZoneManagementService
{
    Task<ZoneManagementResult<ZoneDto>> CreateAsync(
        CreateZoneCommand command,
        CancellationToken cancellationToken = default);

    Task<ZoneManagementResult<ZoneDto>> UpdateAsync(
        UpdateZoneCommand command,
        CancellationToken cancellationToken = default);

    Task<ZoneManagementResult<ZoneStatusChangeDto>> ChangeStatusAsync(
        ChangeZoneStatusCommand command,
        CancellationToken cancellationToken = default);

    Task<ZoneManagementResult<ZoneDto>> AssignAdminAsync(
        AssignZoneAdminCommand command,
        CancellationToken cancellationToken = default);
}
