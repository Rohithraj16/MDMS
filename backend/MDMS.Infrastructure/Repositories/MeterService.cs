using MDMS.Application.Access;
using MDMS.Application.Meters;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Repositories;

public sealed class MeterService(
    ApplicationDbContext dbContext,
    ICurrentUser currentUser,
    TimeProvider timeProvider) : IMeterService
{
    public async Task<MeterMutationResult> CreateAsync(
        CreateMeterRequest request,
        CancellationToken cancellationToken = default)
    {
        if (currentUser.Role is not (Role.ZoneAdmin or Role.Enterprise))
            return new MeterMutationResult(MeterMutationOutcome.Forbidden, ErrorMessage: "Only Zone Admins and Enterprise Admins can create meters.");

        var tariff = request.TariffCategory ?? TariffCategory.Residential;
        var status = request.Status ?? MeterStatus.Active;
        var initialReading = request.LastReading ?? 0m;

        var validation = await ValidatePayloadAsync(
            null, null, request.MeterNumber, request.CustomerId, request.ZoneId, tariff, status, initialReading, cancellationToken);
        if (validation.Result is not null)
            return validation.Result;

        var now = timeProvider.GetUtcNow();
        var meter = new Meter
        {
            MeterNumber = validation.MeterNumber,
            OwnerUserId = validation.Customer!.Id,
            ZoneId = validation.Zone!.Id,
            TariffCategory = tariff,
            Status = status,
            LastReading = initialReading,
            InstalledDate = now
        };

        dbContext.Meters.Add(meter);
        AddAuditLog("Created", $"Meter:{meter.MeterNumber} ({meter.Id})");
        await dbContext.SaveChangesAsync(cancellationToken);

        return new MeterMutationResult(
            MeterMutationOutcome.Success,
            BuildDetailsDto(meter, validation.Customer, validation.Zone, null));
    }

    public async Task<MeterMutationResult> UpdateAsync(
        Guid id,
        UpdateMeterRequest request,
        CancellationToken cancellationToken = default)
    {
        if (currentUser.Role is not (Role.ZoneAdmin or Role.Enterprise))
            return new MeterMutationResult(MeterMutationOutcome.Forbidden, ErrorMessage: "Only Zone Admins and Enterprise Admins can edit meters.");

        var meter = await dbContext.Meters
            .SingleOrDefaultAsync(m => m.Id == id, cancellationToken);
        if (meter is null)
            return new MeterMutationResult(MeterMutationOutcome.NotFound, ErrorMessage: $"No meter exists with id '{id}'.");

        if (currentUser.Role == Role.ZoneAdmin && (!currentUser.ZoneId.HasValue || meter.ZoneId != currentUser.ZoneId.Value))
            return new MeterMutationResult(MeterMutationOutcome.Forbidden, ErrorMessage: "You can only manage meters within your assigned zone.");

        var validation = await ValidatePayloadAsync(
            id, meter.ZoneId, request.MeterNumber, request.CustomerId, request.ZoneId, request.TariffCategory, request.Status, meter.LastReading, cancellationToken);
        if (validation.Result is not null)
            return validation.Result;

        meter.MeterNumber = validation.MeterNumber;
        meter.OwnerUserId = validation.Customer!.Id;
        meter.ZoneId = validation.Zone!.Id;
        meter.TariffCategory = request.TariffCategory;
        meter.Status = request.Status;

        AddAuditLog("Updated", $"Meter:{meter.MeterNumber} ({meter.Id})");
        await dbContext.SaveChangesAsync(cancellationToken);

        var latestTimestamp = await dbContext.MeterReadings.AsNoTracking()
            .Where(r => r.MeterId == meter.Id)
            .Select(r => r.Timestamp)
            .ToListAsync(cancellationToken);

        return new MeterMutationResult(
            MeterMutationOutcome.Success,
            BuildDetailsDto(meter, validation.Customer, validation.Zone, latestTimestamp.Count == 0 ? null : latestTimestamp.Max()));
    }

    public async Task<MeterMutationResult> UpdateStatusAsync(
        Guid id,
        MeterStatus status,
        CancellationToken cancellationToken = default)
    {
        if (currentUser.Role is not (Role.ZoneAdmin or Role.Enterprise))
            return new MeterMutationResult(MeterMutationOutcome.Forbidden, ErrorMessage: "Only Zone Admins and Enterprise Admins can update meter status.");

        if (!Enum.IsDefined(status))
        {
            return new MeterMutationResult(
                MeterMutationOutcome.ValidationError,
                ErrorMessage: "status is not a valid meter status.",
                FieldErrors: new Dictionary<string, string[]> { ["status"] = ["Invalid meter status."] });
        }

        var meter = await dbContext.Meters
            .Include(m => m.Zone)
            .SingleOrDefaultAsync(m => m.Id == id, cancellationToken);
        if (meter is null)
            return new MeterMutationResult(MeterMutationOutcome.NotFound, ErrorMessage: $"No meter exists with id '{id}'.");

        if (currentUser.Role == Role.ZoneAdmin && (!currentUser.ZoneId.HasValue || meter.ZoneId != currentUser.ZoneId.Value))
            return new MeterMutationResult(MeterMutationOutcome.Forbidden, ErrorMessage: "You can only update meters within your assigned zone.");

        meter.Status = status;
        var action = status switch
        {
            MeterStatus.Active => "Activated",
            MeterStatus.Inactive => "Deactivated",
            _ => "Updated"
        };
        AddAuditLog(action, $"Meter:{meter.MeterNumber} ({meter.Id})->Status:{status}");
        await dbContext.SaveChangesAsync(cancellationToken);

        var latestTimestamp = await dbContext.MeterReadings.AsNoTracking()
            .Where(r => r.MeterId == meter.Id)
            .Select(r => r.Timestamp)
            .ToListAsync(cancellationToken);

        var owner = await dbContext.DomainUsers.AsNoTracking()
            .SingleOrDefaultAsync(user => user.Id == meter.OwnerUserId, cancellationToken);
        if (owner is null)
            return new MeterMutationResult(MeterMutationOutcome.NotFound, ErrorMessage: "The meter owner account could not be loaded.");

        return new MeterMutationResult(
            MeterMutationOutcome.Success,
            BuildDetailsDto(meter, owner, meter.Zone!, latestTimestamp.Count == 0 ? null : latestTimestamp.Max()));
    }

    private async Task<(MeterMutationResult? Result, string MeterNumber, User? Customer, Zone? Zone)> ValidatePayloadAsync(
        Guid? existingMeterId,
        Guid? currentMeterZoneId,
        string? rawMeterNumber,
        Guid customerId,
        Guid? requestedZoneId,
        TariffCategory tariffCategory,
        MeterStatus status,
        decimal reading,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        var meterNumber = (rawMeterNumber ?? string.Empty).Trim();

        if (meterNumber.Length is < 3 or > 100)
            errors["meterNumber"] = ["Meter ID must be between 3 and 100 characters."];
        if (customerId == Guid.Empty)
            errors["customerId"] = ["A valid active customer must be selected."];
        if (!Enum.IsDefined(tariffCategory))
            errors["tariffCategory"] = ["Selected tariff category is not supported."];
        if (!Enum.IsDefined(status))
            errors["status"] = ["Selected meter status is not supported."];
        if (reading < 0)
            errors["lastReading"] = ["Initial reading cannot be negative."];

        if (errors.Count > 0)
        {
            return (new MeterMutationResult(
                MeterMutationOutcome.ValidationError,
                ErrorMessage: errors.Values.First()[0],
                FieldErrors: errors), meterNumber, null, null);
        }

        var normalizedLower = meterNumber.ToLowerInvariant();
        var duplicateExists = await dbContext.Meters.AsNoTracking()
            .AnyAsync(m => m.MeterNumber.ToLower() == normalizedLower && (!existingMeterId.HasValue || m.Id != existingMeterId.Value), cancellationToken);
        if (duplicateExists)
        {
            return (new MeterMutationResult(
                MeterMutationOutcome.Conflict,
                ErrorMessage: $"Meter ID '{meterNumber}' already exists.",
                FieldErrors: new Dictionary<string, string[]> { ["meterNumber"] = [$"Meter ID '{meterNumber}' already exists."] }),
                meterNumber, null, null);
        }

        var customer = await dbContext.DomainUsers.AsNoTracking()
            .SingleOrDefaultAsync(u => u.Id == customerId, cancellationToken);
        if (customer is null || !customer.IsActive || customer.Role != Role.EndUser)
        {
            return (new MeterMutationResult(
                MeterMutationOutcome.ValidationError,
                ErrorMessage: "Selected customer must be an active End User account.",
                FieldErrors: new Dictionary<string, string[]> { ["customerId"] = ["Selected customer must be an active End User account."] }),
                meterNumber, null, null);
        }

        var effectiveZoneId = requestedZoneId ?? customer.ZoneId;
        if (!effectiveZoneId.HasValue || effectiveZoneId.Value == Guid.Empty)
        {
            return (new MeterMutationResult(
                MeterMutationOutcome.ValidationError,
                ErrorMessage: "A valid zone is required for the meter.",
                FieldErrors: new Dictionary<string, string[]> { ["zoneId"] = ["A valid zone is required for the meter."] }),
                meterNumber, null, null);
        }

        if (currentUser.Role == Role.ZoneAdmin)
        {
            if (!currentUser.ZoneId.HasValue
                || effectiveZoneId.Value != currentUser.ZoneId.Value
                || customer.ZoneId != currentUser.ZoneId.Value
                || (currentMeterZoneId.HasValue && currentMeterZoneId.Value != currentUser.ZoneId.Value))
            {
                return (new MeterMutationResult(
                    MeterMutationOutcome.Forbidden,
                    ErrorMessage: "Zone Admins can only manage meters and customers assigned to their own zone."),
                    meterNumber, null, null);
            }
        }

        if (customer.ZoneId.HasValue && customer.ZoneId.Value != effectiveZoneId.Value)
        {
            return (new MeterMutationResult(
                MeterMutationOutcome.ValidationError,
                ErrorMessage: "Selected customer belongs to a different zone than the selected zone.",
                FieldErrors: new Dictionary<string, string[]> { ["customerId"] = ["Selected customer does not belong to the selected zone."] }),
                meterNumber, null, null);
        }

        var zone = await dbContext.Zones.AsNoTracking()
            .SingleOrDefaultAsync(z => z.Id == effectiveZoneId.Value, cancellationToken);
        if (zone is null)
        {
            return (new MeterMutationResult(
                MeterMutationOutcome.ValidationError,
                ErrorMessage: "Selected zone does not exist.",
                FieldErrors: new Dictionary<string, string[]> { ["zoneId"] = ["Selected zone does not exist."] }),
                meterNumber, null, null);
        }

        if (zone.Status != ZoneStatus.Active)
        {
            return (new MeterMutationResult(
                MeterMutationOutcome.ValidationError,
                ErrorMessage: $"Zone '{zone.Name}' is inactive and cannot accept meter assignments.",
                FieldErrors: new Dictionary<string, string[]> { ["zoneId"] = [$"Zone '{zone.Name}' is inactive."] }),
                meterNumber, null, null);
        }

        return (null, meterNumber, customer, zone);
    }

    private static MeterDetailsDto BuildDetailsDto(
        Meter meter,
        User owner,
        Zone zone,
        DateTimeOffset? lastReadingAt) =>
        new(
            meter.Id,
            meter.MeterNumber,
            owner.Name,
            zone.Id,
            zone.Name,
            meter.Status,
            meter.LastReading,
            lastReadingAt,
            null,
            meter.InstalledDate,
            meter.TariffCategory,
            owner.Id);

    private void AddAuditLog(string action, string resource)
    {
        if (currentUser.UserId is Guid actorId)
        {
            dbContext.AuditLogs.Add(new AuditLog
            {
                UserId = actorId,
                Action = action,
                Resource = resource,
                Status = AuditLogStatus.Success,
                Timestamp = timeProvider.GetUtcNow()
            });
        }
    }
}
