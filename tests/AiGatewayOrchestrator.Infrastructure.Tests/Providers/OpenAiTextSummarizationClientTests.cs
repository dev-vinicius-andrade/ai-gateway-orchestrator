using System.Net;
using System.Text;
using AiGatewayOrchestrator.Infrastructure.Configuration;
using AiGatewayOrchestrator.Infrastructure.Providers;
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

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => client.SummarizeAsync("user: hello", "openai"));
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
