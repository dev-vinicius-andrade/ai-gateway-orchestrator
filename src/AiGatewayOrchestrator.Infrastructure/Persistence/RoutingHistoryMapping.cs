using System.Text.Json;
using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Infrastructure.Persistence;

/// <summary>
/// Maps routing history entries to and from their storage row. The attempts JSON uses its
/// own storage shape so renaming domain members never breaks rows already written; rows
/// written before attempts recorded their model read with a null <c>ModelId</c>.
/// </summary>
internal static class RoutingHistoryMapping
{
    public static RoutingHistoryEntryEntity ToEntity(RoutingHistoryEntry entry) =>
        new()
        {
            Id = entry.Id,
            OccurredAt = entry.OccurredAt.UtcDateTime,
            Outcome = entry.Outcome.ToString(),
            ServedByGatewayId = entry.ServedByGatewayId,
            ServedByGatewayName = entry.ServedByGatewayName,
            ModelUsed = entry.ModelUsed,
            TokensUsed = entry.TokensUsed,
            InputTokens = entry.InputTokens,
            CacheReadTokens = entry.CacheReadTokens,
            CacheWriteTokens = entry.CacheWriteTokens,
            DurationMs = entry.DurationMs,
            AttemptsJson = JsonSerializer.Serialize(entry.Attempts.Select(ToStored).ToList()),
        };

    public static RoutingHistoryEntry ToDomain(RoutingHistoryEntryEntity entity) =>
        new(
            entity.Id,
            new DateTimeOffset(DateTime.SpecifyKind(entity.OccurredAt, DateTimeKind.Utc)),
            Enum.Parse<RoutingOutcome>(entity.Outcome),
            entity.ServedByGatewayId,
            entity.ServedByGatewayName,
            entity.ModelUsed,
            entity.TokensUsed,
            entity.DurationMs,
            ReadAttempts(entity.AttemptsJson),
            entity.InputTokens,
            entity.CacheReadTokens,
            entity.CacheWriteTokens);

    private static IReadOnlyList<RoutingAttempt> ReadAttempts(string json) =>
        (JsonSerializer.Deserialize<List<StoredAttempt>>(json) ?? [])
            .Select(ToDomain)
            .ToList();

    private static StoredAttempt ToStored(RoutingAttempt attempt) =>
        new(attempt.Order, attempt.GatewayId, attempt.GatewayName, attempt.ProviderType, attempt.Succeeded, attempt.FailureMessage, attempt.ModelId);

    private static RoutingAttempt ToDomain(StoredAttempt stored) =>
        new(stored.Order, stored.GatewayId, stored.GatewayName, stored.ProviderType, stored.Succeeded, stored.FailureMessage, stored.ModelId);

    private sealed record StoredAttempt(
        int Order,
        Guid GatewayId,
        string GatewayName,
        string ProviderType,
        bool Succeeded,
        string? FailureMessage,
        string? ModelId = null);
}
