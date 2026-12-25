using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;

namespace AiGatewayOrchestrator.Application.Services.Usage;

/// <summary>Sums the stored daily totals per gateway and model, most tokens first, then by name.</summary>
public sealed class UsageService(IGatewayUsageStore store, TimeProvider timeProvider) : IUsageService
{
    public async Task<UsageResponse> GetAsync(int days, CancellationToken cancellationToken = default)
    {
        var period = UsagePeriod.Last(days, timeProvider.GetUtcNow());
        var usage = await store.GetAsync(period, cancellationToken);

        return new UsageResponse
        {
            Days = period.Days,
            From = period.From,
            To = period.To,
            Gateways = SumByGateway(usage),
        };
    }

    private static IReadOnlyList<GatewayUsageResponse> SumByGateway(IReadOnlyList<GatewayUsage> usage) =>
        [.. usage
            .GroupBy(row => row.GatewayId)
            .Select(ToGateway)
            .OrderByDescending(gateway => TotalOf(gateway.InputTokens, gateway.CacheReadTokens, gateway.CacheWriteTokens, gateway.OutputTokens))
            .ThenBy(gateway => gateway.GatewayName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(gateway => gateway.GatewayId)];

    private static GatewayUsageResponse ToGateway(IGrouping<Guid, GatewayUsage> rows) =>
        new()
        {
            GatewayId = rows.Key,
            GatewayName = rows.MaxBy(row => row.RecordedAt)!.GatewayName,
            Requests = rows.Sum(row => row.Requests),
            InputTokens = rows.Sum(row => row.InputTokens),
            CacheReadTokens = rows.Sum(row => row.CacheReadTokens),
            CacheWriteTokens = rows.Sum(row => row.CacheWriteTokens),
            OutputTokens = rows.Sum(row => row.OutputTokens),
            Models = SumByModel(rows),
        };

    private static IReadOnlyList<ModelUsageResponse> SumByModel(IEnumerable<GatewayUsage> rows) =>
        [.. rows
            .GroupBy(row => row.ModelId, StringComparer.Ordinal)
            .Select(ToModel)
            .OrderByDescending(model => TotalOf(model.InputTokens, model.CacheReadTokens, model.CacheWriteTokens, model.OutputTokens))
            .ThenBy(model => model.ModelId, StringComparer.OrdinalIgnoreCase)];

    private static ModelUsageResponse ToModel(IGrouping<string, GatewayUsage> rows) =>
        new()
        {
            ModelId = rows.Key,
            Requests = rows.Sum(row => row.Requests),
            InputTokens = rows.Sum(row => row.InputTokens),
            CacheReadTokens = rows.Sum(row => row.CacheReadTokens),
            CacheWriteTokens = rows.Sum(row => row.CacheWriteTokens),
            OutputTokens = rows.Sum(row => row.OutputTokens),
        };

    private static long TotalOf(long input, long cacheRead, long cacheWrite, long output) =>
        input + cacheRead + cacheWrite + output;
}
