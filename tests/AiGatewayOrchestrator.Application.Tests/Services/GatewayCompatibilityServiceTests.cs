using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Application.Services;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace AiGatewayOrchestrator.Application.Tests.Services;

public sealed class GatewayCompatibilityServiceTests
{
    private readonly IGatewayConfigurationRepository _repository = Substitute.For<IGatewayConfigurationRepository>();
    private readonly IGatewayCompatibilityProbe _probe = Substitute.For<IGatewayCompatibilityProbe>();

    private readonly IRoutingHistoryStore _history = Substitute.For<IRoutingHistoryStore>();

    private GatewayCompatibilityService CreateSut() => new(_repository, _probe, _history);

    private void SubscriptionRefusedOutsideClaudeCode()
    {
        ProbeReturns(CompatibilityCheck.AnthropicMessages,
            CompatibilityCheckResult.Failed(CompatibilityCheck.AnthropicMessages, 429, "HTTP 429: rate_limit_error: Error") with { RefusedOutsideClaudeCode = true });
        ProbeReturns(CompatibilityCheck.AnthropicStream,
            CompatibilityCheckResult.Failed(CompatibilityCheck.AnthropicStream, 429, "HTTP 429: rate_limit_error: Error") with { RefusedOutsideClaudeCode = true });
    }

    private static RoutingHistoryEntry HistoryEntry(DateTimeOffset at, Guid gatewayId, bool succeeded) =>
        new(Guid.CreateVersion7(), at, succeeded ? RoutingOutcome.Succeeded : RoutingOutcome.Failed, null, null, null, null, 10,
            [new RoutingAttempt(1, gatewayId, "sub", "anthropic-subscription", succeeded, succeeded ? null : "HTTP 429")]);

    [Fact]
    public async Task CheckAsync_SubscriptionRefusedOutsideClaudeCode_IsClaudeCodeOnlyWithLastServedTime()
    {
        var gateway = StoreGateway("anthropic-subscription");
        SubscriptionRefusedOutsideClaudeCode();
        _history.GetRecentAsync(Arg.Any<RoutingHistoryLimit>(), Arg.Any<CancellationToken>()).Returns(
        [
            HistoryEntry(new DateTimeOffset(2026, 12, 10, 1, 0, 0, TimeSpan.Zero), gateway.Id, succeeded: false),
            HistoryEntry(new DateTimeOffset(2026, 12, 10, 0, 53, 0, TimeSpan.Zero), gateway.Id, succeeded: true),
        ]);

        var response = await CreateSut().CheckAsync(gateway.Id);

        Assert.Equal("claude-code-only", response.ClaudeCode.Verdict);
        Assert.Contains("only on Claude Code's own requests", response.ClaudeCode.Message);
        Assert.EndsWith("It last served a request successfully at 2026-12-10 00:53 UTC.", response.ClaudeCode.Message);
    }

    [Fact]
    public async Task CheckAsync_SubscriptionRefusedWithoutHistory_AsksForAClaudeCodePrompt()
    {
        var gateway = StoreGateway("anthropic-subscription");
        SubscriptionRefusedOutsideClaudeCode();
        _history.GetRecentAsync(Arg.Any<RoutingHistoryLimit>(), Arg.Any<CancellationToken>())
            .Returns<IReadOnlyList<RoutingHistoryEntry>>(_ => throw new InvalidOperationException("db down"));

        var response = await CreateSut().CheckAsync(gateway.Id);

        Assert.Equal("claude-code-only", response.ClaudeCode.Verdict);
        Assert.EndsWith("Send a prompt from Claude Code and check History to confirm.", response.ClaudeCode.Message);
    }

    private GatewayConfiguration StoreGateway(string providerType)
    {
        var gateway = GatewayConfiguration.Create(
            "ghost-cli",
            providerType,
            Priority.From(1),
            "claude-fable-5.2",
            EffortLevel.Medium,
            ultraMode: false,
            new Dictionary<string, string> { ["apiKey"] = "k-123", ["baseUrl"] = "https://ghostcli.example" });
        _repository.GetByIdAsync(gateway.Id, Arg.Any<CancellationToken>()).Returns(gateway);
        _probe.ResolveBaseUrl(gateway).Returns("https://ghostcli.example");
        return gateway;
    }

    private void ProbeReturns(CompatibilityCheck check, CompatibilityCheckResult result) =>
        _probe.RunAsync(Arg.Any<GatewayConfiguration>(), check, Arg.Any<CancellationToken>()).Returns(result);

    private void AllChecksPass()
    {
        ProbeReturns(CompatibilityCheck.OpenAiChat, CompatibilityCheckResult.Passed(CompatibilityCheck.OpenAiChat, 200) with { DurationMs = 10 });
        ProbeReturns(CompatibilityCheck.AnthropicMessages, CompatibilityCheckResult.Passed(CompatibilityCheck.AnthropicMessages, 200) with { DurationMs = 20 });
        ProbeReturns(CompatibilityCheck.AnthropicStream, CompatibilityCheckResult.Passed(CompatibilityCheck.AnthropicStream, 200, "replied: ok") with { DurationMs = 30 });
    }

    [Fact]
    public async Task CheckAsync_UnknownGateway_ThrowsGatewayNotFound()
    {
        await Assert.ThrowsAsync<GatewayNotFoundException>(() => CreateSut().CheckAsync(Guid.CreateVersion7()));
    }

    [Theory]
    [InlineData("anthropic-subscription")]
    [InlineData("anthropic-api-key")]
    public async Task CheckAsync_AnthropicGatewayWithWorkingStream_IsReadyAndSkipsOpenAiChat(string providerType)
    {
        var gateway = StoreGateway(providerType);
        AllChecksPass();

        var response = await CreateSut().CheckAsync(gateway.Id);

        Assert.Equal(["openai-chat", "anthropic-messages", "anthropic-stream"], response.Checks.Select(check => check.Id));
        var openAi = response.Checks[0];
        Assert.Equal("skipped", openAi.Outcome);
        Assert.Equal("not applicable to Anthropic gateways", openAi.Detail);
        Assert.Null(openAi.HttpStatus);
        Assert.Equal(0, openAi.DurationMs);
        await _probe.DidNotReceive().RunAsync(Arg.Any<GatewayConfiguration>(), CompatibilityCheck.OpenAiChat, Arg.Any<CancellationToken>());
        Assert.Equal("ready", response.ClaudeCode.Verdict);
        Assert.Equal("Claude Code can use this gateway through the /v1/messages relay.", response.ClaudeCode.Message);
    }

    [Fact]
    public async Task CheckAsync_ApiKeyGatewayWithWorkingStream_IsConvertibleAndRunsEveryCheck()
    {
        var gateway = StoreGateway("api-key");
        AllChecksPass();

        var response = await CreateSut().CheckAsync(gateway.Id);

        Assert.All(response.Checks, check => Assert.Equal("passed", check.Outcome));
        Assert.Equal([10L, 20L, 30L], response.Checks.Select(check => check.DurationMs));
        Assert.Equal("replied: ok", response.Checks[2].Detail);
        Assert.Equal("convertible", response.ClaudeCode.Verdict);
        Assert.Contains("Create a Claude Code copy", response.ClaudeCode.Message);
        await _probe.Received(1).RunAsync(gateway, CompatibilityCheck.OpenAiChat, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("api-key")]
    [InlineData("anthropic-api-key")]
    [InlineData("anthropic-subscription")]
    public async Task CheckAsync_StreamFailed_IsUnsupportedWithTheStreamDetail(string providerType)
    {
        var gateway = StoreGateway(providerType);
        AllChecksPass();
        ProbeReturns(
            CompatibilityCheck.AnthropicStream,
            CompatibilityCheckResult.Failed(CompatibilityCheck.AnthropicStream, 200, "only ping events, no message_start within 30 s"));

        var response = await CreateSut().CheckAsync(gateway.Id);

        var stream = response.Checks[2];
        Assert.Equal("failed", stream.Outcome);
        Assert.Equal(200, stream.HttpStatus);
        Assert.Equal("unsupported", response.ClaudeCode.Verdict);
        Assert.Equal(
            "Claude Code needs a working Anthropic streaming endpoint. This service's stream failed: only ping events, no message_start within 30 s.",
            response.ClaudeCode.Message);
    }

    [Fact]
    public async Task CheckAsync_UnknownProviderType_SkipsEveryCheckAndIsUnsupported()
    {
        var gateway = StoreGateway("legacy-type");

        var response = await CreateSut().CheckAsync(gateway.Id);

        Assert.All(response.Checks, check => Assert.Equal("skipped", check.Outcome));
        Assert.All(response.Checks, check => Assert.Equal("no provider for type 'legacy-type'", check.Detail));
        await _probe.DidNotReceiveWithAnyArgs().RunAsync(default!, default, default);
        Assert.Equal("unsupported", response.ClaudeCode.Verdict);
        Assert.Contains("skipped", response.ClaudeCode.Message);
    }

    [Fact]
    public async Task CheckAsync_ReportsGatewayFieldsAndLabels()
    {
        var gateway = StoreGateway("api-key");
        AllChecksPass();

        var response = await CreateSut().CheckAsync(gateway.Id);

        Assert.Equal(gateway.Id, response.GatewayId);
        Assert.Equal("ghost-cli", response.GatewayName);
        Assert.Equal("api-key", response.ProviderType);
        Assert.Equal("https://ghostcli.example", response.BaseUrl);
        Assert.Equal("claude-fable-5.2", response.ModelId);
        Assert.True(response.CheckedAt > DateTimeOffset.UtcNow.AddMinutes(-1));
        Assert.Equal(
            ["OpenAI chat completions", "Anthropic messages", "Anthropic streaming (used by Claude Code)"],
            response.Checks.Select(check => check.Label));
    }

    [Fact]
    public async Task CheckAsync_RunsChecksInOrder()
    {
        var gateway = StoreGateway("api-key");
        var order = new List<CompatibilityCheck>();
        _probe.RunAsync(Arg.Any<GatewayConfiguration>(), Arg.Any<CompatibilityCheck>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var check = callInfo.ArgAt<CompatibilityCheck>(1);
                order.Add(check);
                return CompatibilityCheckResult.Passed(check, 200);
            });

        await CreateSut().CheckAsync(gateway.Id);

        Assert.Equal([CompatibilityCheck.OpenAiChat, CompatibilityCheck.AnthropicMessages, CompatibilityCheck.AnthropicStream], order);
    }
}
