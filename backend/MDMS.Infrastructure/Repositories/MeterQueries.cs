using MDMS.Application.Common;
using MDMS.Application.Access;
using MDMS.Application.Meters;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Repositories;

public sealed class MeterQueries(ApplicationDbContext dbContext, ICurrentUser currentUser) : IMeterQueries
{
    private static readonly HashSet<string> AllowedSortFields = new(StringComparer.OrdinalIgnoreCase)
    { "meterNumber", "ownerName", "status", "lastReading", "zoneName" };

    public async Task<PagedResult<MeterListItemDto>> GetPagedAsync(PagedQuery query, Guid? zoneId = null, MeterStatus? status = null, CancellationToken cancellationToken = default)
    {
        var ordered = BuildOrderedQuery(query, zoneId, status, out var meters);
        var totalCount = await meters.CountAsync(cancellationToken);
        var page = query.Page;
        var pageSize = query.PageSize;
        var skip = (int)Math.Min((long)(page - 1) * pageSize, int.MaxValue);
        var pageItems = await ordered.Skip(skip).Take(pageSize)
            .Select(meter => new { meter.Id, meter.MeterNumber, OwnerName = dbContext.Users.Where(user => user.Id == meter.OwnerUserId).Select(user => user.FullName).FirstOrDefault()!, meter.ZoneId, ZoneName = meter.Zone!.Name, meter.Status, meter.LastReading })
            .ToListAsync(cancellationToken);
        var items = await AttachLatestReadingsAsync(pageItems.Select(m => (m.Id, m.MeterNumber, m.OwnerName, m.ZoneId, m.ZoneName, m.Status, m.LastReading)).ToList(), cancellationToken);
        return new PagedResult<MeterListItemDto>(items, totalCount, page, pageSize);
    }

    public async Task<byte[]> ExportCsvAsync(PagedQuery query, Guid? zoneId = null, MeterStatus? status = null, CancellationToken cancellationToken = default)
    {
        var ordered = BuildOrderedQuery(query, zoneId, status, out _);
        var rows = await ordered
            .Take(10000)
            .Select(meter => new { meter.Id, meter.MeterNumber, OwnerName = dbContext.Users.Where(user => user.Id == meter.OwnerUserId).Select(user => user.FullName).FirstOrDefault()!, meter.ZoneId, ZoneName = meter.Zone!.Name, meter.Status, meter.LastReading })
            .ToListAsync(cancellationToken);
        var items = await AttachLatestReadingsAsync(rows.Select(m => (m.Id, m.MeterNumber, m.OwnerName, m.ZoneId, m.ZoneName, m.Status, m.LastReading)).ToList(), cancellationToken);

        return CsvFormatting.BuildCsvBytes(
            ["MeterNumber", "OwnerName", "ZoneName", "Status", "LastReadingKwh", "LastReadingAtUtc"],
            items.Select(item => new[]
            {
                CsvFormatting.EscapeText(item.MeterNumber),
                CsvFormatting.EscapeText(item.OwnerName),
                CsvFormatting.EscapeText(item.ZoneName),
                CsvFormatting.EscapeText(item.Status.ToString()),
                CsvFormatting.FormatDecimal(item.LastReading),
                item.LastReadingAt.HasValue ? CsvFormatting.FormatTimestamp(item.LastReadingAt.Value) : string.Empty
            }));
    }

    private IOrderedQueryable<Meter> BuildOrderedQuery(PagedQuery query, Guid? zoneId, MeterStatus? status, out IQueryable<Meter> filtered)
    {
        var sortBy = string.IsNullOrWhiteSpace(query.SortBy) ? "meterNumber" : query.SortBy.Trim();
        if (!AllowedSortFields.Contains(sortBy)) throw new InvalidPagedQueryException("sortBy", "sortBy must be one of: lastReading, meterNumber, ownerName, status, zoneName.");
        if (status.HasValue && !Enum.IsDefined(status.Value)) throw new InvalidPagedQueryException("status", "status is not a supported meter status.");
        var sortDir = string.IsNullOrWhiteSpace(query.SortDir) ? "asc" : query.SortDir.Trim();
        if (!sortDir.Equals("asc", StringComparison.OrdinalIgnoreCase) && !sortDir.Equals("desc", StringComparison.OrdinalIgnoreCase))
            throw new InvalidPagedQueryException("sortDir", "sortDir must be either 'asc' or 'desc'.");
        if (query.Search is { Length: > 200 }) throw new InvalidPagedQueryException("search", "search cannot exceed 200 characters.");

        IQueryable<Meter> meters = dbContext.Meters.AsNoTracking()
            .ApplyAccessScope(currentUser, meter => (Guid?)meter.ZoneId, meter => (Guid?)meter.OwnerUserId);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            meters = meters.Where(meter => meter.MeterNumber.Contains(search)
                || dbContext.Users.Where(user => user.Id == meter.OwnerUserId).Select(user => user.FullName).FirstOrDefault()!.Contains(search));
        }
        if (zoneId.HasValue) meters = meters.Where(meter => meter.ZoneId == zoneId.Value);
        if (status.HasValue) meters = meters.Where(meter => meter.Status == status.Value);
        filtered = meters;

        var descending = sortDir.Equals("desc", StringComparison.OrdinalIgnoreCase);
        return sortBy.ToLowerInvariant() switch
        {
            "meternumber" => descending ? meters.OrderByDescending(x => x.MeterNumber).ThenBy(x => x.Id) : meters.OrderBy(x => x.MeterNumber).ThenBy(x => x.Id),
            "ownername" => descending
                ? meters.OrderByDescending(x => dbContext.Users.Where(user => user.Id == x.OwnerUserId).Select(user => user.FullName).FirstOrDefault()).ThenBy(x => x.Id)
                : meters.OrderBy(x => dbContext.Users.Where(user => user.Id == x.OwnerUserId).Select(user => user.FullName).FirstOrDefault()).ThenBy(x => x.Id),
            "status" => descending ? meters.OrderByDescending(x => x.Status).ThenBy(x => x.Id) : meters.OrderBy(x => x.Status).ThenBy(x => x.Id),
            "lastreading" => descending ? meters.OrderByDescending(x => x.LastReading).ThenBy(x => x.Id) : meters.OrderBy(x => x.LastReading).ThenBy(x => x.Id),
            "zonename" => descending ? meters.OrderByDescending(x => x.Zone!.Name).ThenBy(x => x.Id) : meters.OrderBy(x => x.Zone!.Name).ThenBy(x => x.Id),
            _ => throw new InvalidPagedQueryException("sortBy", "The requested sortBy field is not allowed.")
        };
    }

    private async Task<List<MeterListItemDto>> AttachLatestReadingsAsync(
        IReadOnlyList<(Guid Id, string MeterNumber, string OwnerName, Guid ZoneId, string ZoneName, MeterStatus Status, decimal LastReading)> rows,
        CancellationToken cancellationToken)
    {
        var meterIds = rows.Select(meter => meter.Id).ToArray();
        var latestByMeter = meterIds.Length == 0
            ? new Dictionary<Guid, DateTimeOffset>()
            : await dbContext.MeterReadings.AsNoTracking()
                .Where(reading => meterIds.Contains(reading.MeterId))
                .GroupBy(reading => reading.MeterId)
                .Select(group => new { MeterId = group.Key, Latest = group.Max(reading => reading.Timestamp) })
                .ToDictionaryAsync(item => item.MeterId, item => item.Latest, cancellationToken);
        return rows.Select(meter => new MeterListItemDto(meter.Id, meter.MeterNumber, meter.OwnerName, meter.ZoneId,
            meter.ZoneName, meter.Status, meter.LastReading, latestByMeter.GetValueOrDefault(meter.Id))).ToList();
    }

    public async Task<MeterDetailsDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var meter = await dbContext.Meters.AsNoTracking()
            .ApplyAccessScope(currentUser, meter => (Guid?)meter.ZoneId, meter => (Guid?)meter.OwnerUserId)
            .Where(meter => meter.Id == id)
            .Select(meter => new { meter.Id, meter.MeterNumber, OwnerName = dbContext.Users.Where(user => user.Id == meter.OwnerUserId).Select(user => user.FullName).FirstOrDefault()!, meter.ZoneId, ZoneName = meter.Zone!.Name, meter.Status, meter.LastReading, meter.InstalledDate, meter.TariffCategory, meter.OwnerUserId })
            .SingleOrDefaultAsync(cancellationToken);
        if (meter is null) return null;
        var timestamps = await dbContext.MeterReadings.AsNoTracking().Where(reading => reading.MeterId == id)
            .Select(reading => reading.Timestamp).ToListAsync(cancellationToken);
        return new MeterDetailsDto(meter.Id, meter.MeterNumber, meter.OwnerName, meter.ZoneId, meter.ZoneName, meter.Status,
            meter.LastReading, timestamps.Count == 0 ? null : timestamps.Max(), null, meter.InstalledDate, meter.TariffCategory, meter.OwnerUserId);
    }

    public async Task<MeterSummaryDto> GetSummaryAsync(Guid? zoneId = null, CancellationToken cancellationToken = default)
    {
        IQueryable<Meter> meters = dbContext.Meters.AsNoTracking()
            .ApplyAccessScope(currentUser, meter => (Guid?)meter.ZoneId, meter => (Guid?)meter.OwnerUserId);
        if (zoneId.HasValue)
        {
            meters = meters.Where(meter => meter.ZoneId == zoneId.Value);
        }

        var grouped = await meters
            .GroupBy(meter => meter.Status)
            .Select(group => new { Status = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);

        var active = grouped.Where(x => x.Status == MeterStatus.Active).Sum(x => x.Count);
        var inactive = grouped.Where(x => x.Status == MeterStatus.Inactive).Sum(x => x.Count);
        var faulty = grouped.Where(x => x.Status == MeterStatus.Faulty).Sum(x => x.Count);
        var retired = grouped.Where(x => x.Status == MeterStatus.Retired).Sum(x => x.Count);

        return new MeterSummaryDto(active + inactive + faulty + retired, active, inactive, faulty, retired);
    }

    public async Task<PagedResult<MeterReadingDto>?> GetReadingsAsync(Guid meterId, DateOnly? from, DateOnly? to, string? range, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        if (from.HasValue && to.HasValue && from.Value > to.Value) throw new InvalidPagedQueryException("from", "from must be on or before to.");
        DateOnly? start = from;
        DateOnly? end = to;
        if (!from.HasValue && !to.HasValue && !string.IsNullOrWhiteSpace(range))
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            start = range.Trim().ToLowerInvariant() switch
            {
                "day" => today.AddDays(-1), "week" => today.AddDays(-7), "month" => today.AddMonths(-1), "year" => today.AddYears(-1),
                _ => throw new InvalidPagedQueryException("range", "range must be one of: day, week, month, year.")
            };
            end = today;
        }
        else if (!string.IsNullOrWhiteSpace(range) && !new[] { "day", "week", "month", "year" }.Contains(range.Trim(), StringComparer.OrdinalIgnoreCase))
            throw new InvalidPagedQueryException("range", "range must be one of: day, week, month, year.");

        var accessibleMeter = dbContext.Meters.AsNoTracking()
            .ApplyAccessScope(currentUser, meter => (Guid?)meter.ZoneId, meter => (Guid?)meter.OwnerUserId);
        if (!await accessibleMeter.AnyAsync(meter => meter.Id == meterId, cancellationToken)) return null;
        IQueryable<MeterReading> readings = dbContext.MeterReadings.AsNoTracking().Where(reading => reading.MeterId == meterId);
        if (start.HasValue) readings = readings.Where(reading => reading.Timestamp >= start.Value.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        if (end.HasValue) readings = readings.Where(reading => reading.Timestamp < end.Value.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        var totalCount = await readings.CountAsync(cancellationToken);
        var skip = (int)Math.Min((long)(page - 1) * pageSize, int.MaxValue);
        var rows = await readings.OrderBy(reading => reading.Timestamp).ThenBy(reading => reading.Id).Skip(skip).Take(pageSize)
            .Select(reading => new { reading.Timestamp, reading.Value, reading.Id }).ToListAsync(cancellationToken);
        var result = new List<MeterReadingDto>(rows.Count);
        decimal? previous = null;
        if (rows.Count > 0)
            previous = await dbContext.MeterReadings.AsNoTracking().Where(reading => reading.MeterId == meterId && reading.Timestamp < rows[0].Timestamp)
                .OrderByDescending(reading => reading.Timestamp).ThenByDescending(reading => reading.Id)
                .Select(reading => (decimal?)reading.Value).FirstOrDefaultAsync(cancellationToken);
        foreach (var row in rows)
        {
            result.Add(new MeterReadingDto(row.Timestamp, row.Value, previous.HasValue ? row.Value - previous.Value : null, null));
            previous = row.Value;
        }
        return new PagedResult<MeterReadingDto>(result, totalCount, page, pageSize);
    }
}
