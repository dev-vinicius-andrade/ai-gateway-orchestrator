using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Interfaces;

namespace AiGatewayOrchestrator.Application.Services;

/// <summary>
/// Runs the protocol checks against a gateway one after another (the probe gives each its own
/// deadline) and decides whether Claude Code can use it. Check ids, outcomes and verdicts
/// (ready / convertible / unsupported) are a frontend contract. Only the Anthropic stream
/// check decides the verdict: it is what Claude Code uses through the /v1/messages relay.
/// </summary>
public sealed class GatewayCompatibilityService(
    IGatewayConfigurationRepository repository,
    IGatewayCompatibilityProbe probe) : IGatewayCompatibilityService
{
    public const string NotApplicableToAnthropic = "not applicable to Anthropic gateways";

    private const string Ready = "ready";
    private const string Convertible = "convertible";
    private const string Unsupported = "unsupported";

    private const string ReadyMessage = "Claude Code can use this gateway through the /v1/messages relay.";
    private const string ConvertibleMessage =
        "This service speaks the Anthropic streaming format. Create a Claude Code copy (anthropic-api-key with the same base URL and key) to use it from Claude Code.";
    private const string UnsupportedPrefix = "Claude Code needs a working Anthropic streaming endpoint.";

    private static readonly IReadOnlyList<CompatibilityCheck> Checks =
        [CompatibilityCheck.OpenAiChat, CompatibilityCheck.AnthropicMessages, CompatibilityCheck.AnthropicStream];

    public async Task<GatewayCompatibilityResponse> CheckAsync(Guid gatewayId, CancellationToken cancellationToken = default)
    {
        var gateway = await FetchConfigurationOrThrowAsync(gatewayId, cancellationToken);
        var results = await RunChecksAsync(gateway, cancellationToken);
        return Respond(gateway, probe.ResolveBaseUrl(gateway), results);
    }

    private async Task<GatewayConfiguration> FetchConfigurationOrThrowAsync(Guid gatewayId, CancellationToken cancellationToken)
    {
        var configuration = await repository.GetByIdAsync(gatewayId, cancellationToken);
        return configuration ?? throw new GatewayNotFoundException(gatewayId);
    }

    // Sequential on purpose: parallel probes would hit the same service at once and blur which check failed why.
    private async Task<IReadOnlyList<CompatibilityCheckResult>> RunChecksAsync(GatewayConfiguration gateway, CancellationToken cancellationToken)
    {
        var results = new List<CompatibilityCheckResult>(Checks.Count);
        foreach (var check in Checks)
            results.Add(await RunCheckAsync(gateway, check, cancellationToken));

        return results;
    }

    private Task<CompatibilityCheckResult> RunCheckAsync(GatewayConfiguration gateway, CompatibilityCheck check, CancellationToken cancellationToken) =>
        SkipReason(gateway.ProviderType, check) is { } reason
            ? Task.FromResult(CompatibilityCheckResult.Skipped(check, reason))
            : probe.RunAsync(gateway, check, cancellationToken);

    // Anthropic gateways only ever speak the Messages API; api-key gateways are probed for both
    // protocols (a service may speak either or both); unknown types cannot be probed at all.
    private static string? SkipReason(string providerType, CompatibilityCheck check) => (providerType, check) switch
    {
        (var type, CompatibilityCheck.OpenAiChat) when AnthropicProviderTypes.IsAnthropic(type) => NotApplicableToAnthropic,
        (var type, _) when AnthropicProviderTypes.IsAnthropic(type) || ApiKeyProviderType.Is(type) => null,
        (var type, _) => $"no provider for type '{type}'",
    };

    private static ClaudeCodeCompatibilityResponse DecideClaudeCode(string providerType, CompatibilityCheckResult stream) => stream switch
    {
        { IsPassed: false } => Verdict(Unsupported, DescribeUnsupported(stream)),
        _ when AnthropicProviderTypes.IsAnthropic(providerType) => Verdict(Ready, ReadyMessage),
        _ when ApiKeyProviderType.Is(providerType) => Verdict(Convertible, ConvertibleMessage),
        _ => Verdict(Unsupported, DescribeUnsupported(stream)),
    };

    private static string DescribeUnsupported(CompatibilityCheckResult stream)
    {
        var reason = string.IsNullOrWhiteSpace(stream.Detail) ? "no details" : stream.Detail.TrimEnd('.', ' ');
        return stream.Outcome == CompatibilityOutcome.Skipped
            ? $"{UnsupportedPrefix} The streaming check was skipped: {reason}."
            : $"{UnsupportedPrefix} This service's stream failed: {reason}.";
    }

    private static ClaudeCodeCompatibilityResponse Verdict(string verdict, string message) =>
        new() { Verdict = verdict, Message = message };

    private static GatewayCompatibilityResponse Respond(
        GatewayConfiguration gateway,
        string? baseUrl,
        IReadOnlyList<CompatibilityCheckResult> results) =>
        new()
        {
            GatewayId = gateway.Id,
            GatewayName = gateway.Name,
            ProviderType = gateway.ProviderType,
            BaseUrl = baseUrl,
            ModelId = gateway.ModelId,
            CheckedAt = DateTimeOffset.UtcNow,
            Checks = results.Select(result => (CompatibilityCheckResponse)result).ToList(),
            ClaudeCode = DecideClaudeCode(gateway.ProviderType, results.Single(result => result.Check == CompatibilityCheck.AnthropicStream)),
        };
}
