using System.Text.RegularExpressions;
using MDMS.Application.Access;
using MDMS.Application.Zones;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Repositories;

public sealed partial class ZoneService(
    ApplicationDbContext dbContext,
    ICurrentUser currentUser,
    TimeProvider timeProvider) : IZoneService
{
    [GeneratedRegex(@"^\d{6}$")]
    private static partial Regex PincodeRegex();

    public async Task<ZoneMutationResult> CreateAsync(
        CreateZoneRequest request,
        CancellationToken cancellationToken = default)
    {
        if (currentUser.Role != Role.Enterprise)
            return new ZoneMutationResult(ZoneMutationOutcome.Forbidden, ErrorMessage: "Only enterprise administrators can create zones.");

        var validation = await ValidatePayloadAsync(
            null, request.Name, request.Location, request.Pincode, request.Description,
            request.AdminUserId, request.Status, request.Latitude, request.Longitude, cancellationToken);
        if (validation.Result is not null)
            return validation.Result;

        var admin = validation.Admin!;
        var zone = new Zone
        {
            Name = validation.Name,
            Location = validation.Location,
            Pincode = validation.Pincode,
            Description = validation.Description,
            AdminUserId = admin.Id,
            Status = request.Status,
            Latitude = request.Latitude,
            Longitude = request.Longitude
        };

        dbContext.Zones.Add(zone);
        if (!admin.ZoneId.HasValue)
            admin.ZoneId = zone.Id;

        AddAuditLog("Created", $"Zone:{zone.Name} ({zone.Id})");
        await dbContext.SaveChangesAsync(cancellationToken);

        return new ZoneMutationResult(
            ZoneMutationOutcome.Success,
            new ZoneDto(zone.Id, zone.Name, zone.Location, zone.Pincode, zone.Description, admin.Name, 0, zone.Status, zone.AdminUserId, zone.Latitude, zone.Longitude));
    }

    public async Task<ZoneMutationResult> UpdateAsync(
        Guid id,
        UpdateZoneRequest request,
        CancellationToken cancellationToken = default)
    {
        if (currentUser.Role != Role.Enterprise)
            return new ZoneMutationResult(ZoneMutationOutcome.Forbidden, ErrorMessage: "Only enterprise administrators can update zones.");

        var zone = await dbContext.Zones
            .Include(z => z.Meters)
            .SingleOrDefaultAsync(z => z.Id == id, cancellationToken);
        if (zone is null)
            return new ZoneMutationResult(ZoneMutationOutcome.NotFound, ErrorMessage: $"No zone exists with id '{id}'.");

        var validation = await ValidatePayloadAsync(
            id, request.Name, request.Location, request.Pincode, request.Description,
            request.AdminUserId, request.Status, request.Latitude, request.Longitude, cancellationToken);
        if (validation.Result is not null)
            return validation.Result;

        var admin = validation.Admin!;
        zone.Name = validation.Name;
        zone.Location = validation.Location;
        zone.Pincode = validation.Pincode;
        zone.Description = validation.Description;
        zone.AdminUserId = admin.Id;
        zone.Status = request.Status;
        zone.Latitude = request.Latitude;
        zone.Longitude = request.Longitude;

        if (!admin.ZoneId.HasValue)
            admin.ZoneId = zone.Id;

        AddAuditLog("Updated", $"Zone:{zone.Name} ({zone.Id})");
        await dbContext.SaveChangesAsync(cancellationToken);

        return new ZoneMutationResult(
            ZoneMutationOutcome.Success,
            new ZoneDto(zone.Id, zone.Name, zone.Location, zone.Pincode, zone.Description, admin.Name, zone.Meters.Count, zone.Status, zone.AdminUserId, zone.Latitude, zone.Longitude));
    }

    public async Task<ZoneMutationResult> UpdateStatusAsync(
        Guid id,
        ZoneStatus status,
        CancellationToken cancellationToken = default)
    {
        if (currentUser.Role != Role.Enterprise)
            return new ZoneMutationResult(ZoneMutationOutcome.Forbidden, ErrorMessage: "Only enterprise administrators can change zone status.");

        if (!Enum.IsDefined(status))
        {
            return new ZoneMutationResult(
                ZoneMutationOutcome.ValidationError,
                ErrorMessage: "status must be Active or Inactive.",
                FieldErrors: new Dictionary<string, string[]> { ["status"] = ["Status must be Active or Inactive."] });
        }

        var zone = await dbContext.Zones
            .Include(z => z.AdminUser)
            .Include(z => z.Meters)
            .SingleOrDefaultAsync(z => z.Id == id, cancellationToken);
        if (zone is null)
            return new ZoneMutationResult(ZoneMutationOutcome.NotFound, ErrorMessage: $"No zone exists with id '{id}'.");

        zone.Status = status;
        var action = status == ZoneStatus.Active ? "Activated" : "Deactivated";
        AddAuditLog(action, $"Zone:{zone.Name} ({zone.Id})->Status:{status}");
        await dbContext.SaveChangesAsync(cancellationToken);

        return new ZoneMutationResult(
            ZoneMutationOutcome.Success,
            new ZoneDto(zone.Id, zone.Name, zone.Location, zone.Pincode, zone.Description, zone.AdminUser?.Name ?? string.Empty, zone.Meters.Count, zone.Status, zone.AdminUserId, zone.Latitude, zone.Longitude));
    }

    private async Task<(ZoneMutationResult? Result, string Name, string Location, string Pincode, string? Description, User? Admin)> ValidatePayloadAsync(
        Guid? existingZoneId,
        string? rawName,
        string? rawLocation,
        string? rawPincode,
        string? rawDescription,
        Guid adminUserId,
        ZoneStatus status,
        double? latitude,
        double? longitude,
        CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        var name = (rawName ?? string.Empty).Trim();
        var location = (rawLocation ?? string.Empty).Trim();
        var pincode = (rawPincode ?? string.Empty).Trim();
        var description = string.IsNullOrWhiteSpace(rawDescription) ? null : rawDescription.Trim();

        if (name.Length is < 2 or > 200)
            errors["name"] = ["Zone name is required and must be between 2 and 200 characters."];
        if (location.Length is < 2 or > 300)
            errors["location"] = ["Location is required and must be between 2 and 300 characters."];
        if (!PincodeRegex().IsMatch(pincode))
            errors["pincode"] = ["Pincode must be a 6-digit numeric code."];
        if (description is { Length: > 2000 })
            errors["description"] = ["Description cannot exceed 2000 characters."];
        if (!Enum.IsDefined(status))
            errors["status"] = ["Status must be Active or Inactive."];
        if (latitude.HasValue && (double.IsNaN(latitude.Value) || latitude.Value < -90 || latitude.Value > 90))
            errors["latitude"] = ["Latitude must be between -90 and 90."];
        if (longitude.HasValue && (double.IsNaN(longitude.Value) || longitude.Value < -180 || longitude.Value > 180))
            errors["longitude"] = ["Longitude must be between -180 and 180."];
        if (adminUserId == Guid.Empty)
            errors["adminUserId"] = ["A valid active Zone Admin must be selected."];

        if (errors.Count > 0)
        {
            var firstError = errors.Values.First()[0];
            return (new ZoneMutationResult(ZoneMutationOutcome.ValidationError, ErrorMessage: firstError, FieldErrors: errors), name, location, pincode, description, null);
        }

        var normalizedLower = name.ToLowerInvariant();
        var duplicateExists = await dbContext.Zones.AsNoTracking()
            .AnyAsync(z => z.Name.ToLower() == normalizedLower && (!existingZoneId.HasValue || z.Id != existingZoneId.Value), cancellationToken);
        if (duplicateExists)
        {
            return (new ZoneMutationResult(
                ZoneMutationOutcome.Conflict,
                ErrorMessage: $"A zone named '{name}' already exists.",
                FieldErrors: new Dictionary<string, string[]> { ["name"] = [$"A zone named '{name}' already exists."] }),
                name, location, pincode, description, null);
        }

        var admin = await dbContext.Users
            .SingleOrDefaultAsync(u => u.Id == adminUserId, cancellationToken);
        if (admin is null || !admin.IsActive || admin.Role != Role.ZoneAdmin)
        {
            return (new ZoneMutationResult(
                ZoneMutationOutcome.ValidationError,
                ErrorMessage: "Selected user must be an active Zone Admin.",
                FieldErrors: new Dictionary<string, string[]> { ["adminUserId"] = ["Selected user must be an active Zone Admin."] }),
                name, location, pincode, description, null);
        }

        return (null, name, location, pincode, description, admin);
    }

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
