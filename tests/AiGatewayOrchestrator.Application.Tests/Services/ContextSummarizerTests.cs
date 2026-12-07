using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Services;
using AiGatewayOrchestrator.Domain.Records;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace AiGatewayOrchestrator.Application.Tests.Services;

public sealed class ContextSummarizerTests
{
    private readonly ITextSummarizationClient _client = Substitute.For<ITextSummarizationClient>();
    private readonly ContextSummarizer _summarizer;

    public ContextSummarizerTests() =>
        _summarizer = new ContextSummarizer(_client, NullLogger<ContextSummarizer>.Instance);

    private static IReadOnlyList<ChatMessage> Messages(params string[] contents) =>
        contents.Select(c => new ChatMessage("user", c)).ToList();

    [Fact]
    public async Task SummarizeAsync_ClientSuccess_ReturnsNoticeAndUserSummary()
    {
        _client.SummarizeAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns("the AI summary");

        var result = await _summarizer.SummarizeAsync(Messages("hello"), "openai");

        Assert.Equal(2, result.Count);
        Assert.Equal("system", result[0].Role);
        Assert.Contains("openai", result[0].Content);
        Assert.Contains("failed", result[0].Content);
        Assert.Equal("user", result[1].Role);
        Assert.Equal("the AI summary", result[1].Content);
    }

    [Fact]
    public async Task SummarizeAsync_ClientSuccess_SendsTranscriptToClient()
    {
        _client.SummarizeAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns("s");

        await _summarizer.SummarizeAsync(Messages("m1", "m2"), "anthropic");

        await _client.Received(1).SummarizeAsync(
            $"user: m1{Environment.NewLine}user: m2",
            "anthropic",
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SummarizeAsync_ClientThrows_FallsBackToHeuristicRecentThree()
    {
        _client.SummarizeAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("HTTP down"));
        var messages = Messages("old1", "old2", "old3", "recent1", "recent2", "recent3");

        var result = await _summarizer.SummarizeAsync(messages, "gemini");

        Assert.Equal(4, result.Count);
        Assert.Equal("system", result[0].Role);
        Assert.Contains("gemini", result[0].Content);
        Assert.Equal("recent1", result[1].Content);
        Assert.Equal("recent2", result[2].Content);
        Assert.Equal("recent3", result[3].Content);
    }

    [Fact]
    public async Task SummarizeAsync_ClientThrows_KeepsAllMessagesWhenUnderLimit()
    {
        _client.SummarizeAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("HTTP down"));

        var result = await _summarizer.SummarizeAsync(Messages("msg1", "msg2"), "anthropic");

        Assert.Equal(3, result.Count);
        Assert.Equal("msg1", result[1].Content);
        Assert.Equal("msg2", result[2].Content);
    }

    [Fact]
    public async Task SummarizeAsync_ClientThrowsWithEmptyMessages_ReturnsNoticeOnly()
    {
        _client.SummarizeAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("HTTP down"));

        var result = await _summarizer.SummarizeAsync([], "openai");

        Assert.Single(result);
        Assert.Equal("system", result[0].Role);
    }

    [Fact]
    public async Task SummarizeAsync_ClientSuccessWithEmptyMessages_ReturnsNoticeAndSummary()
    {
        _client.SummarizeAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns("empty conversation summary");

        var result = await _summarizer.SummarizeAsync([], "openai");

        Assert.Equal(2, result.Count);
        Assert.Equal("empty conversation summary", result[1].Content);
    }

    [Fact]
    public async Task SummarizeAsync_ClientCancellation_Propagates()
    {
        _client.SummarizeAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new OperationCanceledException());

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => _summarizer.SummarizeAsync(Messages("m"), "openai"));
    }

    [Fact]
    public async Task SummarizeAsync_ForwardsCancellationTokenToClient()
    {
        using var cts = new CancellationTokenSource();
        _client.SummarizeAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns("s");

        await _summarizer.SummarizeAsync(Messages("m"), "openai", cts.Token);

        await _client.Received(1).SummarizeAsync(
            Arg.Any<string>(), Arg.Any<string>(), cts.Token);
    }
}