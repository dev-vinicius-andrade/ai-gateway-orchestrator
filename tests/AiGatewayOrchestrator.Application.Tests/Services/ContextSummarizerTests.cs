using AiGatewayOrchestrator.Application.Exceptions;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Services;
using AiGatewayOrchestrator.Domain.Records;
using Microsoft.Extensions.Logging;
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
    public async Task SummarizeAsync_ClientSuccess_ReturnsNoticeSummaryAndLastUserMessage()
    {
        _client.SummarizeAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns("the AI summary");

        var result = await _summarizer.SummarizeAsync(Messages("hello"), "openai");

        Assert.Equal(3, result.Count);
        Assert.Equal("system", result[0].Role);
        Assert.Contains("openai", result[0].Content);
        Assert.Contains("failed", result[0].Content);
        Assert.Equal("system", result[1].Role);
        Assert.Equal("the AI summary", result[1].Content);
        Assert.Equal(new ChatMessage("user", "hello"), result[2]);
    }

    [Fact]
    public async Task SummarizeAsync_ClientSuccess_KeepsCallerSystemMessagesFirst_AndLatestQuestionVerbatim()
    {
        _client.SummarizeAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns("the AI summary");
        IReadOnlyList<ChatMessage> messages =
        [
            new("system", "be brief"),
            new("system", "answer in French"),
            new("user", "q1"),
            new("assistant", "a1"),
            new("user", "What is the integral of x^2?"),
        ];

        var result = await _summarizer.SummarizeAsync(messages, "openai");

        Assert.Equal(["system", "system", "system", "system", "user"], result.Select(m => m.Role));
        Assert.Equal("be brief", result[0].Content);
        Assert.Equal("answer in French", result[1].Content);
        Assert.Contains("openai", result[2].Content);
        Assert.Equal("the AI summary", result[3].Content);
        Assert.Equal("What is the integral of x^2?", result[4].Content);
    }

    [Fact]
    public async Task SummarizeAsync_ClientThrows_HeuristicKeepsCallerSystemMessages()
    {
        _client.SummarizeAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("HTTP down"));
        IReadOnlyList<ChatMessage> messages =
        [
            new("system", "SYSTEM-INSTRUCTIONS"),
            new("user", "u1"), new("assistant", "a1"),
            new("user", "u2"), new("assistant", "a2"),
            new("user", "u3"),
        ];

        var result = await _summarizer.SummarizeAsync(messages, "gemini");

        Assert.Equal(["system", "system", "user", "assistant", "user"], result.Select(m => m.Role));
        Assert.Equal("SYSTEM-INSTRUCTIONS", result[0].Content);
        Assert.Contains("gemini", result[1].Content);
        Assert.Equal(["u2", "a2", "u3"], result.Skip(2).Select(m => m.Content));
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
    public async Task SummarizeAsync_CallerCancellation_Propagates()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        _client.SummarizeAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new OperationCanceledException(cts.Token));

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => _summarizer.SummarizeAsync(Messages("m"), "openai", cts.Token));
    }

    [Fact]
    public async Task SummarizeAsync_ClientCancellationWithoutCallerCancel_FallsBackToHeuristic()
    {
        _client.SummarizeAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TaskCanceledException("HttpClient.Timeout elapsed"));

        var result = await _summarizer.SummarizeAsync(Messages("m"), "openai");

        Assert.Equal(2, result.Count);
        Assert.Equal("m", result[1].Content);
    }

    [Fact]
    public async Task SummarizeAsync_NotConfigured_FallsBackWithSingleDebugLog()
    {
        var logger = new ListLogger();
        var summarizer = new ContextSummarizer(_client, logger);
        _client.SummarizeAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new SummarizationNotConfiguredException("not configured"));

        var result = await summarizer.SummarizeAsync(Messages("m"), "openai");

        Assert.Equal(2, result.Count);
        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Debug, entry.Level);
        Assert.Null(entry.Exception);
    }

    [Fact]
    public async Task SummarizeAsync_ConfiguredClientFails_LogsOneWarning()
    {
        var logger = new ListLogger();
        var summarizer = new ContextSummarizer(_client, logger);
        _client.SummarizeAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("HTTP down"));

        await summarizer.SummarizeAsync(Messages("m"), "openai");

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
    }

    private sealed class ListLogger : ILogger<ContextSummarizer>
    {
        public List<(LogLevel Level, Exception? Exception)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, exception));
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