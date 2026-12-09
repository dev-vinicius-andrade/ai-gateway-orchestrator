using System.Net;
using System.Text;
using AiGatewayOrchestrator.Application.Exceptions;
using AiGatewayOrchestrator.Application.Services;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Infrastructure.Configuration;
using AiGatewayOrchestrator.Infrastructure.Providers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Infrastructure.Tests.Providers;

public sealed class OpenAiTextSummarizationClientTests
{
    private readonly RecordingHandler _handler = new();
    private readonly OpenAiTextSummarizationClient _client;

    public OpenAiTextSummarizationClientTests() =>
        _client = new OpenAiTextSummarizationClient(
            new HttpClient(_handler),
            Options.Create(new SummarizationOptions
            {
                BaseUrl = "https://summarizer.example.com",
                ApiKey = "summarizer-key",
                Model = "gpt-5-mini",
            }),
            NullLogger<OpenAiTextSummarizationClient>.Instance);

    private static HttpResponseMessage JsonBody(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task SummarizeAsync_PostsToConfiguredChatCompletionsUrl()
    {
        _handler.NextResponse = JsonBody("{\"choices\":[{\"message\":{\"content\":\"summary text\"}}]}");

        await _client.SummarizeAsync("user: hello", "openai");

        Assert.Equal("https://summarizer.example.com/v1/chat/completions", _handler.Request!.RequestUri!.ToString());
    }

    [Fact]
    public async Task SummarizeAsync_SendsBearerApiKeyHeader()
    {
        _handler.NextResponse = JsonBody("{\"choices\":[{\"message\":{\"content\":\"s\"}}]}");

        await _client.SummarizeAsync("user: hello", "openai");

        Assert.Equal("Bearer summarizer-key", _handler.Request!.Headers.Authorization?.ToString());
    }

    [Fact]
    public async Task SummarizeAsync_SendsModelSystemPromptAndTranscript()
    {
        _handler.NextResponse = JsonBody("{\"choices\":[{\"message\":{\"content\":\"s\"}}]}");

        await _client.SummarizeAsync("user: hello\nassistant: hi", "api-key");

        var body = _handler.Body!;
        Assert.Contains("\"model\":\"gpt-5-mini\"", body);
        Assert.Contains("summarize", body);
        Assert.Contains("api-key", body);
        Assert.Contains("user: hello\\nassistant: hi", body);
    }

    [Fact]
    public async Task SummarizeAsync_ReturnsCompletionContent()
    {
        _handler.NextResponse = JsonBody("{\"choices\":[{\"message\":{\"content\":\"the summary\"}}]}");

        var summary = await _client.SummarizeAsync("user: hello", "openai");

        Assert.Equal("the summary", summary);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task SummarizeAsync_ThrowsOnHttpErrorStatus(HttpStatusCode status)
    {
        _handler.NextResponse = new HttpResponseMessage(status);

        await Assert.ThrowsAsync<ProviderRequestException>(
            () => _client.SummarizeAsync("user: hello", "openai"));
    }

    [Fact]
    public async Task SummarizeAsync_ThrowsOnTimeout()
    {
        using var http = new HttpClient(new TimeoutHandler());
        var client = new OpenAiTextSummarizationClient(
            http,
            Options.Create(new SummarizationOptions { BaseUrl = "https://x", ApiKey = "k", Model = "m" }),
            NullLogger<OpenAiTextSummarizationClient>.Instance);

        await Assert.ThrowsAsync<ProviderRequestException>(
            () => client.SummarizeAsync("user: hello", "openai"));
    }

    [Fact]
    public async Task SummarizeAsync_ThrowsWhenSettingsIncomplete()
    {
        var client = new OpenAiTextSummarizationClient(
            new HttpClient(_handler),
            Options.Create(new SummarizationOptions()),
            NullLogger<OpenAiTextSummarizationClient>.Instance);

        await Assert.ThrowsAsync<SummarizationNotConfiguredException>(
            () => client.SummarizeAsync("user: hello", "openai"));
        Assert.Null(_handler.Request);
    }

    [Fact]
    public async Task SummarizeAsync_Unconfigured_ThroughContextSummarizer_FallsBackWithoutWarnings()
    {
        var clientLogger = new ListLogger<OpenAiTextSummarizationClient>();
        var summarizerLogger = new ListLogger<ContextSummarizer>();
        var client = new OpenAiTextSummarizationClient(
            new HttpClient(_handler),
            Options.Create(new SummarizationOptions()),
            clientLogger);
        var summarizer = new ContextSummarizer(client, summarizerLogger);

        var result = await summarizer.SummarizeAsync([new ChatMessage("user", "hi")], "api-key");

        Assert.Equal(2, result.Count);
        Assert.Null(_handler.Request);
        var entries = clientLogger.Levels.Concat(summarizerLogger.Levels).ToList();
        Assert.Equal([LogLevel.Debug], entries);
    }

    [Fact]
    public async Task SummarizeAsync_ConfiguredAndFailing_ThroughContextSummarizer_LogsOneWarning()
    {
        _handler.NextResponse = new HttpResponseMessage(HttpStatusCode.InternalServerError);
        var clientLogger = new ListLogger<OpenAiTextSummarizationClient>();
        var summarizerLogger = new ListLogger<ContextSummarizer>();
        var client = new OpenAiTextSummarizationClient(
            new HttpClient(_handler),
            Options.Create(new SummarizationOptions { BaseUrl = "https://x", ApiKey = "k", Model = "m" }),
            clientLogger);
        var summarizer = new ContextSummarizer(client, summarizerLogger);

        await summarizer.SummarizeAsync([new ChatMessage("user", "hi")], "api-key");

        var warnings = clientLogger.Levels.Concat(summarizerLogger.Levels).Count(level => level >= LogLevel.Warning);
        Assert.Equal(1, warnings);
    }

    private sealed class ListLogger<T> : ILogger<T>
    {
        public List<LogLevel> Levels { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Levels.Add(logLevel);
    }

    [Fact]
    public async Task SummarizeAsync_ThrowsWhenCompletionContentMissing()
    {
        _handler.NextResponse = JsonBody("{\"choices\":[]}");

        await Assert.ThrowsAsync<ProviderRequestException>(
            () => _client.SummarizeAsync("user: hello", "openai"));
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public HttpResponseMessage? NextResponse { get; set; }
        public HttpRequestMessage? Request { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            if (request.Content is not null)
                Body = await request.Content.ReadAsStringAsync(cancellationToken);

            return NextResponse ?? throw new InvalidOperationException("No response configured");
        }
    }

    private sealed class TimeoutHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromException<HttpResponseMessage>(new TaskCanceledException("timeout"));
    }
}
