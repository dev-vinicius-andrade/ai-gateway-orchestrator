using System.Net;
using System.Text;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using AiGatewayOrchestrator.Infrastructure.Configuration;
using AiGatewayOrchestrator.Infrastructure.Providers;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Infrastructure.Tests.Providers;

public sealed class ApiKeyGatewayProviderTests
{
    private readonly RecordingHandler _handler = new();
    private readonly ApiKeyGatewayProvider _provider;

    public ApiKeyGatewayProviderTests() =>
        _provider = new ApiKeyGatewayProvider(
            new HttpClient(_handler),
            Options.Create(new ApiKeyGatewayOptions
            {
                BaseUrl = "https://gateway.example.com",
                ApiKey = "models-key",
            }));

    private static GatewayPrompt CreatePrompt(
        IReadOnlyDictionary<string, string>? credentials = null,
        EffortLevel? effortLevel = null) =>
        new(
            "test prompt",
            [new ChatMessage("user", "hello")],
            "gpt-5",
            effortLevel ?? EffortLevel.Medium,
            UltraMode: false,
            credentials);

    private static HttpResponseMessage JsonBody(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static IReadOnlyDictionary<string, string> Credentials(
        string baseUrl = "https://gateway.example.com",
        string apiKey = "secret-key") =>
        new Dictionary<string, string>
        {
            ["baseUrl"] = baseUrl,
            ["apiKey"] = apiKey,
        };

    [Theory]
    [InlineData("api-key", true)]
    [InlineData("API-KEY", true)]
    [InlineData("anthropic-subscription", false)]
    [InlineData("", false)]
    public void CanHandle_ReturnsExpectedResult(string providerType, bool expected) =>
        Assert.Equal(expected, _provider.CanHandle(providerType));

    [Fact]
    public async Task SendPromptAsync_PostsToConfiguredChatCompletionsUrl()
    {
        _handler.NextResponse = JsonBody(
            "{\"model\":\"gpt-5\",\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"hi\"}}]}");

        await _provider.SendPromptAsync(CreatePrompt(Credentials("https://custom.example.com/")));

        Assert.Equal("https://custom.example.com/v1/chat/completions", _handler.Request!.RequestUri!.ToString());
    }

    [Fact]
    public async Task SendPromptAsync_SendsBearerApiKeyHeader()
    {
        _handler.NextResponse = JsonBody(
            "{\"choices\":[{\"message\":{\"content\":\"hi\"}}]}");

        await _provider.SendPromptAsync(CreatePrompt(Credentials(apiKey: "key-abc")));

        Assert.Equal("Bearer key-abc", _handler.Request!.Headers.Authorization?.ToString());
    }

    [Theory]
    [InlineData("low", "low")]
    [InlineData("medium", "medium")]
    [InlineData("high", "high")]
    // Documented effort mapping: max has no OpenAI-compatible reasoning_effort
    // counterpart, so it clamps to high (the strongest supported value).
    [InlineData("max", "high")]
    public async Task SendPromptAsync_MapsEffortLevelToReasoningEffort(string effort, string expected)
    {
        _handler.NextResponse = JsonBody(
            "{\"choices\":[{\"message\":{\"content\":\"hi\"}}]}");

        await _provider.SendPromptAsync(CreatePrompt(Credentials(), EffortLevel.From(effort)));

        Assert.Contains($"\"reasoning_effort\":\"{expected}\"", _handler.Body!);
    }

    [Fact]
    public async Task SendPromptAsync_SendsModelAndUltraModeInBody()
    {
        _handler.NextResponse = JsonBody(
            "{\"choices\":[{\"message\":{\"content\":\"hi\"}}]}");

        await _provider.SendPromptAsync(CreatePrompt(Credentials(), EffortLevel.Low));

        Assert.Contains("\"model\":\"gpt-5\"", _handler.Body!);
        Assert.Contains("\"ultraMode\":false", _handler.Body!);
        Assert.Contains("\"role\":\"user\",\"content\":\"hello\"", _handler.Body!);
    }

    [Fact]
    public async Task SendPromptAsync_MapsResponseToGatewayResponse()
    {
        _handler.NextResponse = JsonBody(
            "{\"model\":\"gpt-5\",\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"the answer\"}}],\"usage\":{\"completion_tokens\":11}}");

        var response = await _provider.SendPromptAsync(CreatePrompt(Credentials()));

        Assert.Equal("the answer", response.Content);
        Assert.Equal("gpt-5", response.ModelUsed);
        Assert.Equal(11, response.TokensUsed);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \n ")]
    public async Task SendPromptAsync_BlankContent_ThrowsSoTheEngineFailsOver(string content)
    {
        _handler.NextResponse = JsonBody(
            $"{{\"model\":\"gpt-5\",\"choices\":[{{\"message\":{{\"role\":\"assistant\",\"content\":{System.Text.Json.JsonSerializer.Serialize(content)}}}}}]}}");

        var exception = await Assert.ThrowsAsync<ProviderRequestException>(
            () => _provider.SendPromptAsync(CreatePrompt(Credentials())));

        Assert.Contains("empty content", exception.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task ListModelsAsync_WithoutCredentialsAndNoDefaultApiKey_ThrowsNotConfiguredWithoutHttpCall(string? apiKey)
    {
        var provider = new ApiKeyGatewayProvider(
            new HttpClient(_handler),
            Options.Create(new ApiKeyGatewayOptions { ApiKey = apiKey }));

        var exception = await Assert.ThrowsAsync<ProviderRequestException>(
            () => provider.ListModelsAsync(credentials: null));

        Assert.Contains("model listing is not configured", exception.Message);
        Assert.Null(_handler.Request);
    }

    [Fact]
    public void ProviderType_IsApiKey() =>
        Assert.Equal("api-key", _provider.ProviderType);

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task SendPromptAsync_MapsHttpErrorStatusToProviderFailure(HttpStatusCode status)
    {
        _handler.NextResponse = new HttpResponseMessage(status);

        var exception = await Assert.ThrowsAsync<ProviderRequestException>(
            () => _provider.SendPromptAsync(CreatePrompt(Credentials())));

        Assert.Contains(((int)status).ToString(), exception.Message);
    }

    [Fact]
    public async Task SendPromptAsync_MapsTimeoutToProviderFailure()
    {
        using var http = new HttpClient(new TimeoutHandler());
        var provider = new ApiKeyGatewayProvider(
            http,
            Options.Create(new ApiKeyGatewayOptions { BaseUrl = "https://gateway.example.com", ApiKey = "k" }));

        await Assert.ThrowsAsync<ProviderRequestException>(
            () => provider.SendPromptAsync(CreatePrompt(Credentials())));
    }

    [Fact]
    public async Task SendPromptAsync_ThrowsWhenApiKeyCredentialMissing()
    {
        var exception = await Assert.ThrowsAsync<ProviderRequestException>(
            () => _provider.SendPromptAsync(CreatePrompt(new Dictionary<string, string> { ["baseUrl"] = "https://x" })));

        Assert.Contains("apiKey", exception.Message);
    }

    [Fact]
    public async Task SendPromptAsync_ThrowsWhenBaseUrlCredentialMissing()
    {
        var exception = await Assert.ThrowsAsync<ProviderRequestException>(
            () => _provider.SendPromptAsync(CreatePrompt(new Dictionary<string, string> { ["apiKey"] = "k" })));

        Assert.Contains("baseUrl", exception.Message);
    }

    [Fact]
    public async Task ListModelsAsync_WithoutCredentials_RequestsConfiguredDefaultGateway()
    {
        _handler.NextResponse = JsonBody(
            "{\"data\":[{\"id\":\"gpt-5\"},{\"id\":\"gpt-5-mini\"}]}");

        var models = await _provider.ListModelsAsync(credentials: null);

        Assert.Equal("https://gateway.example.com/v1/models", _handler.Request!.RequestUri!.ToString());
        Assert.Equal("Bearer models-key", _handler.Request.Headers.Authorization?.ToString());
        Assert.Equal(2, models.Count);
        Assert.Contains(models, m => m.Id == "gpt-5");
        Assert.Contains(models, m => m.Id == "gpt-5-mini");
    }

    [Fact]
    public async Task ListModelsAsync_WithCredentials_RequestsTheGatewaysOwnBaseUrlAndKey()
    {
        _handler.NextResponse = JsonBody(
            "{\"data\":[{\"id\":\"llama-4\"}]}");

        var models = await _provider.ListModelsAsync(Credentials("https://own.example.com/", "own-key"));

        Assert.Equal(HttpMethod.Get, _handler.Request!.Method);
        Assert.Equal("https://own.example.com/v1/models", _handler.Request.RequestUri!.ToString());
        Assert.Equal("Bearer own-key", _handler.Request.Headers.Authorization?.ToString());
        Assert.Equal([new ModelInfo("llama-4", "llama-4", SupportsUltraMode: false)], models);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task ListModelsAsync_WithCredentials_MapsErrorStatusToTypedFailure(HttpStatusCode status)
    {
        _handler.NextResponse = new HttpResponseMessage(status);

        var exception = await Assert.ThrowsAsync<ProviderRequestException>(
            () => _provider.ListModelsAsync(Credentials()));

        Assert.Equal(status, exception.StatusCode);
        Assert.False(exception.IsTimeout);
        Assert.DoesNotContain("secret-key", exception.Message);
        Assert.DoesNotContain("gateway.example.com", exception.Message);
    }

    [Fact]
    public async Task ListModelsAsync_WithoutCredentials_MapsErrorStatusToTypedFailure()
    {
        _handler.NextResponse = new HttpResponseMessage(HttpStatusCode.Unauthorized);

        var exception = await Assert.ThrowsAsync<ProviderRequestException>(() => _provider.ListModelsAsync(credentials: null));

        Assert.Equal(HttpStatusCode.Unauthorized, exception.StatusCode);
    }

    [Fact]
    public async Task ListModelsAsync_WithCredentials_MapsTimeoutToTypedFailure()
    {
        using var http = new HttpClient(new TimeoutHandler());
        var provider = new ApiKeyGatewayProvider(http, Options.Create(new ApiKeyGatewayOptions()));

        var exception = await Assert.ThrowsAsync<ProviderRequestException>(
            () => provider.ListModelsAsync(Credentials()));

        Assert.True(exception.IsTimeout);
        Assert.Null(exception.StatusCode);
    }

    [Fact]
    public async Task ListModelsAsync_WithCredentialsMissingApiKey_ThrowsWithoutHttpCall()
    {
        var exception = await Assert.ThrowsAsync<ProviderRequestException>(
            () => _provider.ListModelsAsync(new Dictionary<string, string> { ["baseUrl"] = "https://x" }));

        Assert.Contains("apiKey", exception.Message);
        Assert.Null(_handler.Request);
    }

    [Fact]
    public async Task ListModelsAsync_WithRelativeBaseUrl_ThrowsWithoutEchoingIt()
    {
        var exception = await Assert.ThrowsAsync<ProviderRequestException>(
            () => _provider.ListModelsAsync(Credentials(baseUrl: "not-a-url?token=hidden")));

        Assert.Contains("baseUrl", exception.Message);
        Assert.DoesNotContain("hidden", exception.Message);
        Assert.Null(_handler.Request);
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

    [Theory]
    // prompt_tokens includes the cached ones.
    [InlineData("""{"prompt_tokens":100,"completion_tokens":11,"prompt_tokens_details":{"cached_tokens":64}}""", 36, 64, 11)]
    [InlineData("""{"prompt_tokens":100,"completion_tokens":11}""", 100, null, 11)]
    [InlineData("""{"prompt_tokens":10,"completion_tokens":11,"prompt_tokens_details":{"cached_tokens":64}}""", 0, 64, 11)]
    // A total alone says nothing about the parts.
    [InlineData("""{"total_tokens":111}""", null, null, null)]
    // Odd shapes are unknown and never fail an answered prompt.
    [InlineData("""{"prompt_tokens":"100","completion_tokens":11,"prompt_tokens_details":[]}""", null, null, 11)]
    [InlineData("""{"prompt_tokens":12.5,"completion_tokens":11,"prompt_tokens_details":null}""", null, null, 11)]
    public async Task SendPromptAsync_ReadsTheReportedUsage(string usage, int? input, int? cacheRead, int? output)
    {
        _handler.NextResponse = JsonBody("{\"choices\":[{\"message\":{\"content\":\"hi\"}}],\"usage\":" + usage + "}");

        var response = await _provider.SendPromptAsync(CreatePrompt(Credentials()));

        Assert.Equal(new TokenUsage(input, cacheRead, null, output), response.Usage);
        Assert.Equal(output ?? 0, response.TokensUsed);
    }

    [Fact]
    public async Task SendPromptAsync_BlankContent_FailureCarriesTheReportedUsage()
    {
        _handler.NextResponse = JsonBody("""{"choices":[{"message":{"content":""}}],"usage":{"prompt_tokens":5,"completion_tokens":900}}""");

        var exception = await Assert.ThrowsAsync<ProviderRequestException>(() => _provider.SendPromptAsync(CreatePrompt(Credentials())));

        Assert.Equal(new TokenUsage(5, null, null, 900), exception.Usage);
    }
}
