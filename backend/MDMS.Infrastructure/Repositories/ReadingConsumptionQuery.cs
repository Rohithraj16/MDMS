using System.Linq.Expressions;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Repositories;

internal static class ReadingConsumptionQuery
{
    public static IQueryable<TResult> Create<TResult>(
        ApplicationDbContext dbContext,
        DateTimeOffset fromInclusive,
        DateTimeOffset toExclusive,
        Expression<Func<MeterReading, decimal?, TResult>> projection,
        DateTimeOffset asOf,
        Guid? userId = null,
        Guid? zoneId = null,
        bool activeMetersOnly = false,
        Guid? meterId = null)
    {
        IQueryable<MeterReading> readings = dbContext.MeterReadings.AsNoTracking()
            .Where(reading =>
                reading.Timestamp >= fromInclusive &&
                reading.Timestamp < toExclusive &&
                reading.Timestamp <= asOf);

        if (userId.HasValue)
            readings = readings.Where(reading => reading.Meter!.OwnerUserId == userId.Value);
        if (zoneId.HasValue)
            readings = readings.Where(reading => reading.Meter!.ZoneId == zoneId.Value);
        if (meterId.HasValue)
            readings = readings.Where(reading => reading.MeterId == meterId.Value);
        if (activeMetersOnly)
            readings = readings.Where(reading => reading.Meter!.Status == MeterStatus.Active);

        var readingsWithPreviousValue = readings.Select(reading => new ReadingWithPreviousValue
        {
            Reading = reading,
            PreviousValue = dbContext.MeterReadings.AsNoTracking()
                .Where(previous => previous.MeterId == reading.MeterId &&
                    previous.Timestamp < reading.Timestamp)
                .OrderByDescending(previous => previous.Timestamp)
                .Select(previous => (decimal?)previous.Value)
                .FirstOrDefault()
        });

        var source = Expression.Parameter(typeof(ReadingWithPreviousValue), "row");
        var readingExpression = Expression.Property(source, nameof(ReadingWithPreviousValue.Reading));
        var previousValueExpression = Expression.Property(source, nameof(ReadingWithPreviousValue.PreviousValue));
        var body = new ProjectionParameterReplacer(
                projection.Parameters[0], readingExpression,
                projection.Parameters[1], previousValueExpression)
            .Visit(projection.Body)!;
        var selector = Expression.Lambda<Func<ReadingWithPreviousValue, TResult>>(body, source);

        return readingsWithPreviousValue
            .Where(reading => reading.PreviousValue.HasValue)
            .Select(selector);
    }

    public static DateTimeOffset UtcMidnight(DateOnly date) =>
        new(date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));

    private sealed class ReadingWithPreviousValue
    {
        public required MeterReading Reading { get; init; }
        public decimal? PreviousValue { get; init; }
    }

    private sealed class ProjectionParameterReplacer(
        ParameterExpression firstParameter,
        Expression firstReplacement,
        ParameterExpression secondParameter,
        Expression secondReplacement) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node)
        {
            if (node == firstParameter)
                return firstReplacement;
            if (node == secondParameter)
                return secondReplacement;
            return base.VisitParameter(node);
        }
    }
}
