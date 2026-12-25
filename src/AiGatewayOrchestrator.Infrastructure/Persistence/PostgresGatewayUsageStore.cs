using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace AiGatewayOrchestrator.Infrastructure.Persistence;

/// <summary>
/// Daily token totals in <c>GatewayUsageDaily</c>. An increment is one INSERT ... ON CONFLICT
/// DO UPDATE statement, so concurrent increments of the same row add up in the database.
/// </summary>
internal sealed class PostgresGatewayUsageStore(GatewayDbContext context) : IGatewayUsageStore
{
    public Task AddAsync(GatewayUsage usage, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(usage);
        var updatedAt = usage.RecordedAt.UtcDateTime;

        return context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "GatewayUsageDaily"
                ("Day", "GatewayId", "ModelId", "GatewayName", "Requests", "InputTokens", "CacheReadTokens", "CacheWriteTokens", "OutputTokens", "UpdatedAt")
            VALUES
                ({usage.Day}, {usage.GatewayId}, {usage.ModelId}, {usage.GatewayName}, {usage.Requests}, {usage.InputTokens}, {usage.CacheReadTokens}, {usage.CacheWriteTokens}, {usage.OutputTokens}, {updatedAt})
            ON CONFLICT ("Day", "GatewayId", "ModelId") DO UPDATE SET
                "GatewayName" = excluded."GatewayName",
                "Requests" = "GatewayUsageDaily"."Requests" + excluded."Requests",
                "InputTokens" = "GatewayUsageDaily"."InputTokens" + excluded."InputTokens",
                "CacheReadTokens" = "GatewayUsageDaily"."CacheReadTokens" + excluded."CacheReadTokens",
                "CacheWriteTokens" = "GatewayUsageDaily"."CacheWriteTokens" + excluded."CacheWriteTokens",
                "OutputTokens" = "GatewayUsageDaily"."OutputTokens" + excluded."OutputTokens",
                "UpdatedAt" = excluded."UpdatedAt"
            """,
            cancellationToken);
    }

    public async Task<IReadOnlyList<GatewayUsage>> GetAsync(UsagePeriod period, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(period);
        var (from, to) = (period.From, period.To);
        var rows = await context.GatewayUsageDaily
            .AsNoTracking()
            .Where(e => e.Day >= from && e.Day <= to)
            .ToListAsync(cancellationToken);

        return rows.Select(ToDomain).ToList();
    }

    private static GatewayUsage ToDomain(GatewayUsageDailyEntity entity) =>
        new(
            new DateTimeOffset(DateTime.SpecifyKind(entity.UpdatedAt, DateTimeKind.Utc)),
            entity.GatewayId,
            entity.GatewayName,
            entity.ModelId,
            entity.Requests,
            entity.InputTokens,
            entity.CacheReadTokens,
            entity.CacheWriteTokens,
            entity.OutputTokens);
}
