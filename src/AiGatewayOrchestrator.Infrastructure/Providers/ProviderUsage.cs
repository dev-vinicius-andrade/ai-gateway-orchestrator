using System.Text.Json;
using System.Text.Json.Serialization;
using AiGatewayOrchestrator.Domain.Records;

namespace AiGatewayOrchestrator.Infrastructure.Providers;

/// <summary>The <c>usage</c> object of an Anthropic Messages reply: input tokens exclude the cached ones.</summary>
internal sealed record AnthropicUsage(
    [property: JsonPropertyName("output_tokens")] int? OutputTokens,
    [property: JsonPropertyName("input_tokens")] JsonElement InputTokens,
    [property: JsonPropertyName("cache_read_input_tokens")] JsonElement CacheReadTokens,
    [property: JsonPropertyName("cache_creation_input_tokens")] JsonElement CacheWriteTokens)
{
    public TokenUsage ToTokenUsage() =>
        new(UsageCount.Read(InputTokens), UsageCount.Read(CacheReadTokens), UsageCount.Read(CacheWriteTokens), UsageCount.Reported(OutputTokens));
}

/// <summary>
/// The <c>usage</c> object of an OpenAI-compatible chat completion. <c>prompt_tokens</c> includes
/// <c>prompt_tokens_details.cached_tokens</c>; cache writes are not part of the format.
/// </summary>
internal sealed record ChatCompletionsUsage(
    [property: JsonPropertyName("completion_tokens")] int? CompletionTokens,
    [property: JsonPropertyName("prompt_tokens")] JsonElement PromptTokens,
    [property: JsonPropertyName("prompt_tokens_details")] JsonElement PromptTokensDetails)
{
    public TokenUsage ToTokenUsage()
    {
        var cached = UsageCount.Read(PromptTokensDetails, "cached_tokens");
        return new TokenUsage(UncachedPromptTokens(cached), cached, CacheWriteTokens: null, UsageCount.Reported(CompletionTokens));
    }

    private int? UncachedPromptTokens(int? cached) =>
        UsageCount.Read(PromptTokens) is { } prompt ? Math.Max(0, prompt - (cached ?? 0)) : null;
}

/// <summary>
/// Lenient readers for token counts: a missing or odd value (text, fraction, negative) is
/// unknown, never a reason to fail a prompt that was answered.
/// </summary>
internal static class UsageCount
{
    public static int? Read(JsonElement value) =>
        value.ValueKind is JsonValueKind.Number && value.TryGetInt32(out var count) ? Reported(count) : null;

    public static int? Read(JsonElement parent, string propertyName) =>
        parent.ValueKind is JsonValueKind.Object && parent.TryGetProperty(propertyName, out var value) ? Read(value) : null;

    public static int? Reported(int? count) => count >= 0 ? count : null;
}
