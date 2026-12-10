using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.ValueObjects;
using AiGatewayOrchestrator.Infrastructure.Compatibility;
using AiGatewayOrchestrator.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Infrastructure.Tests.Compatibility;

public sealed class HttpGatewayCompatibilityProbeTests
{
    private const string Key = "sk-stored-secret-0123456789";
    private const string ThirdPartyUrl = "https://ghostcli.example";

    private readonly ProbeHandler _handler = new();

    private HttpGatewayCompatibilityProbe CreateSut(TimeSpan? deadline = null) =>
        new(
            new HttpClient(_handler) { Timeout = Timeout.InfiniteTimeSpan },
            Options.Create(new AnthropicGatewayOptions { BaseUrl = "http://fake-anthropic:9000" }),
            Options.Create(new GatewayCompatibilityOptions { CheckTimeout = deadline ?? TimeSpan.FromSeconds(30) }));

    private static GatewayConfiguration Gateway(string providerType, IReadOnlyDictionary<string, string>? credentials = null) =>
        GatewayConfiguration.Create(
            "ghost-cli",
            providerType,
            Priority.From(1),
            "claude-fable-5.2",
            EffortLevel.Medium,
            ultraMode: false,
            credentials ?? new Dictionary<string, string> { ["baseUrl"] = ThirdPartyUrl, ["apiKey"] = Key });

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static HttpResponseMessage Text(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "text/plain") };

    private static HttpResponseMessage Sse(string wire) =>
        new(HttpStatusCode.OK) { Content = new StringContent(wire, Encoding.UTF8, "text/event-stream") };

    /// <summary>A 200 event stream that sends <paramref name="wire"/>, then stays open and silent.</summary>
    private static HttpResponseMessage HangingSse(string wire)
    {
        var content = new StreamContent(new HangingStream(Encoding.UTF8.GetBytes(wire)));
        content.Headers.ContentType = new("text/event-stream");
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    private static string Event(string name, string data) => $"event: {name}\ndata: {data}\n\n";

    private static readonly string CompleteStream =
        Event("message_start", """{"type":"message_start","message":{"id":"msg_1","type":"message","role":"assistant","content":[]}}""") +
        Event("ping", """{"type":"ping"}""") +
        Event("content_block_start", """{"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}""") +
        Event("content_block_delta", """{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"ok"}}""") +
        Event("content_block_stop", """{"type":"content_block_stop","index":0}""") +
        Event("message_delta", """{"type":"message_delta","delta":{"stop_reason":"end_turn"}}""") +
        Event("message_stop", """{"type":"message_stop"}""");

    [Fact]
    public async Task OpenAiChat_Passes_PostingTheTinyPromptWithBearerKey()
    {
        _handler.Respond = _ => Json(HttpStatusCode.OK, """{"choices":[{"message":{"role":"assistant","content":"ok"}}]}""");

        var result = await CreateSut().RunAsync(Gateway("api-key"), CompatibilityCheck.OpenAiChat);

        Assert.Equal(CompatibilityOutcome.Passed, result.Outcome);
        Assert.Equal(200, result.HttpStatus);
        Assert.Equal("replied: ok", result.Detail);
        var request = _handler.Requests.Single();
        Assert.Equal($"{ThirdPartyUrl}/v1/chat/completions", request.Url);
        Assert.Equal($"Bearer {Key}", request.Authorization);
        Assert.Equal("claude-fable-5.2", (string?)request.Body!["model"]);
        Assert.Equal(16, (int?)request.Body["max_tokens"]);
        Assert.Equal("Reply with the single word: ok", (string?)request.Body["messages"]![0]!["content"]);
    }

    [Fact]
    public async Task AnthropicMessages_ApiKeyGateway_PassesAtItsBaseUrlWithKeyInBothHeaders()
    {
        _handler.Respond = _ => Json(HttpStatusCode.OK, """{"id":"msg_1","type":"message","content":[{"type":"text","text":"ok"}]}""");

        var result = await CreateSut().RunAsync(Gateway("api-key"), CompatibilityCheck.AnthropicMessages);

        Assert.Equal(CompatibilityOutcome.Passed, result.Outcome);
        Assert.Equal("replied: ok", result.Detail);
        var request = _handler.Requests.Single();
        Assert.Equal($"{ThirdPartyUrl}/v1/messages", request.Url);
        Assert.Equal(Key, request.XApiKey);
        Assert.Equal($"Bearer {Key}", request.Authorization);
        Assert.Equal("2023-06-01", request.AnthropicVersion);
        Assert.Null(request.Body!["stream"]);
    }

    [Fact]
    public async Task AnthropicMessages_AnthropicApiKeyGatewayWithoutBaseUrl_UsesTheRelayTargetAndXApiKeyOnly()
    {
        _handler.Respond = _ => Json(HttpStatusCode.OK, """{"type":"message","content":[]}""");
        var gateway = Gateway("anthropic-api-key", new Dictionary<string, string> { ["apiKey"] = Key });

        var result = await CreateSut().RunAsync(gateway, CompatibilityCheck.AnthropicMessages);

        Assert.Equal(CompatibilityOutcome.Passed, result.Outcome);
        Assert.Null(result.Detail);
        var request = _handler.Requests.Single();
        Assert.Equal("http://fake-anthropic:9000/v1/messages", request.Url);
        Assert.Equal(Key, request.XApiKey);
        Assert.Null(request.Authorization);
    }

    [Fact]
    public async Task AnthropicMessages_SubscriptionGateway_UsesBearerTokenAndOAuthBeta()
    {
        _handler.Respond = _ => Json(HttpStatusCode.OK, """{"type":"message","content":[]}""");
        var gateway = Gateway("anthropic-subscription", new Dictionary<string, string> { ["oauthAccessToken"] = Key, ["baseUrl"] = ThirdPartyUrl });

        await CreateSut().RunAsync(gateway, CompatibilityCheck.AnthropicMessages);

        var request = _handler.Requests.Single();
        Assert.Equal("http://fake-anthropic:9000/v1/messages", request.Url);
        Assert.Equal($"Bearer {Key}", request.Authorization);
        Assert.Equal("oauth-2025-04-20", request.Beta);
    }

    [Fact]
    public async Task AnthropicMessages_TwoHundredWithoutAnthropicMessage_Fails()
    {
        _handler.Respond = _ => Json(HttpStatusCode.OK, """{"choices":[]}""");

        var result = await CreateSut().RunAsync(Gateway("api-key"), CompatibilityCheck.AnthropicMessages);

        Assert.Equal(CompatibilityOutcome.Failed, result.Outcome);
        Assert.Equal(200, result.HttpStatus);
        Assert.StartsWith("HTTP 200 but the body is not an Anthropic message", result.Detail);
    }

    [Theory]
    [InlineData(CompatibilityCheck.OpenAiChat)]
    [InlineData(CompatibilityCheck.AnthropicMessages)]
    [InlineData(CompatibilityCheck.AnthropicStream)]
    public async Task HttpError_ReportsStatusAndUpstreamMessageWithTheKeyMasked(CompatibilityCheck check)
    {
        _handler.Respond = _ => Json(
            HttpStatusCode.Unauthorized,
            $$$"""{"type":"error","error":{"type":"authentication_error","message":"invalid x-api-key:\n  {{{Key}}}"}}""");

        var result = await CreateSut().RunAsync(Gateway("api-key"), check);

        Assert.Equal(CompatibilityOutcome.Failed, result.Outcome);
        Assert.Equal(401, result.HttpStatus);
        Assert.Equal("HTTP 401: authentication_error: invalid x-api-key: ***", result.Detail);
    }

    [Fact]
    public async Task HttpError_AppendsRateLimitHeadersAndRequestId()
    {
        _handler.Respond = _ =>
        {
            var response = Json(HttpStatusCode.TooManyRequests, """{"type":"error","error":{"type":"rate_limit_error","message":"Error"}}""");
            response.Headers.TryAddWithoutValidation("retry-after", "120");
            response.Headers.TryAddWithoutValidation("anthropic-ratelimit-unified-status", "rejected");
            response.Headers.TryAddWithoutValidation("request-id", "req_123");
            response.Headers.TryAddWithoutValidation("x-unrelated", "ignored");
            return response;
        };

        var result = await CreateSut().RunAsync(Gateway("api-key"), CompatibilityCheck.AnthropicMessages);

        Assert.Equal(
            "HTTP 429: rate_limit_error: Error (retry-after: 120; anthropic-ratelimit-unified-status: rejected; request-id: req_123)",
            result.Detail);
    }

    [Theory]
    [InlineData("anthropic-subscription", false, CompatibilityCheck.AnthropicStream, true)]
    [InlineData("anthropic-subscription", false, CompatibilityCheck.AnthropicMessages, true)]
    [InlineData("anthropic-subscription", true, CompatibilityCheck.AnthropicStream, false)]
    [InlineData("anthropic-api-key", false, CompatibilityCheck.AnthropicStream, false)]
    public async Task Bare429RateLimitOnSubscription_IsFlaggedAsRefusedOutsideClaudeCode(
        string providerType, bool withUnifiedHeader, CompatibilityCheck check, bool expected)
    {
        _handler.Respond = _ =>
        {
            var response = Json(HttpStatusCode.TooManyRequests, """{"type":"error","error":{"type":"rate_limit_error","message":"Error"}}""");
            if (withUnifiedHeader)
                response.Headers.TryAddWithoutValidation("anthropic-ratelimit-unified-status", "rejected");
            return response;
        };
        var gateway = GatewayConfiguration.Create("sub", providerType, Priority.From(1), "claude-opus-5-5", EffortLevel.Medium, false,
            new Dictionary<string, string> { ["oauthAccessToken"] = Key, ["apiKey"] = Key });

        var result = await CreateSut().RunAsync(gateway, check);

        Assert.Equal(expected, result.RefusedOutsideClaudeCode);
    }

    [Fact]
    public async Task HttpError_PlainBody_KeepsTheFirst120CharactersWithWhitespaceCollapsed()
    {
        var body = "error   code:\n502 " + Key + " " + new string('x', 300);
        _handler.Respond = _ => Text(HttpStatusCode.BadGateway, body);

        var result = await CreateSut().RunAsync(Gateway("api-key"), CompatibilityCheck.AnthropicMessages);

        Assert.Equal(502, result.HttpStatus);
        Assert.StartsWith("HTTP 502: error code: 502 *** xxx", result.Detail);
        Assert.Equal("HTTP 502: ".Length + 120, result.Detail!.Length);
        Assert.DoesNotContain(Key, result.Detail);
    }

    [Fact]
    public async Task HttpError_EmptyBody_IsJustTheStatus()
    {
        _handler.Respond = _ => new HttpResponseMessage(HttpStatusCode.NotFound);

        var result = await CreateSut().RunAsync(Gateway("api-key"), CompatibilityCheck.AnthropicStream);

        Assert.Equal(404, result.HttpStatus);
        Assert.Equal("HTTP 404", result.Detail);
    }

    [Fact]
    public async Task HttpError_LongUpstreamMessage_IsCappedAt300Characters()
    {
        _handler.Respond = _ => Json(HttpStatusCode.BadRequest, $$$"""{"error":{"message":"{{{new string('m', 500)}}}"}}""");

        var result = await CreateSut().RunAsync(Gateway("api-key"), CompatibilityCheck.OpenAiChat);

        Assert.Equal(300, result.Detail!.Length);
    }

    [Fact]
    public async Task AnthropicStream_CompleteStream_PassesWithTheReply()
    {
        _handler.Respond = _ => Sse(CompleteStream);

        var result = await CreateSut().RunAsync(Gateway("anthropic-api-key"), CompatibilityCheck.AnthropicStream);

        Assert.Equal(CompatibilityOutcome.Passed, result.Outcome);
        Assert.Equal(200, result.HttpStatus);
        Assert.Equal("replied: ok", result.Detail);
        Assert.True((bool?)_handler.Requests.Single().Body!["stream"]);
    }

    [Fact]
    public async Task AnthropicStream_CompleteStreamThatStaysOpen_PassesWithoutWaitingForTheDeadline()
    {
        _handler.Respond = _ => HangingSse(CompleteStream);

        var result = await CreateSut(TimeSpan.FromSeconds(20)).RunAsync(Gateway("anthropic-api-key"), CompatibilityCheck.AnthropicStream);

        Assert.Equal(CompatibilityOutcome.Passed, result.Outcome);
        Assert.True(result.DurationMs < 10_000, $"took {result.DurationMs} ms");
    }

    [Fact]
    public async Task AnthropicStream_OnlyPings_FailsAtTheDeadlineSayingWhatWasSeen()
    {
        _handler.Respond = _ => HangingSse(Event("ping", """{"type":"ping"}""") + Event("ping", """{"type":"ping"}"""));

        var result = await CreateSut(TimeSpan.FromMilliseconds(300)).RunAsync(Gateway("api-key"), CompatibilityCheck.AnthropicStream);

        Assert.Equal(CompatibilityOutcome.Failed, result.Outcome);
        Assert.Equal(200, result.HttpStatus);
        Assert.Equal("only ping events, no message_start within 0.3 s", result.Detail);
        Assert.True(result.DurationMs >= 250, $"took {result.DurationMs} ms");
    }

    [Fact]
    public async Task AnthropicStream_EndsAfterMessageStart_FailsWithoutText()
    {
        _handler.Respond = _ => Sse(Event("message_start", """{"type":"message_start","message":{}}"""));

        var result = await CreateSut().RunAsync(Gateway("api-key"), CompatibilityCheck.AnthropicStream);

        Assert.Equal("stream ended after message_start without text", result.Detail);
    }

    [Fact]
    public async Task AnthropicStream_ErrorEvent_ReportsTypeAndMessage()
    {
        _handler.Respond = _ => HangingSse(
            Event("message_start", """{"type":"message_start","message":{}}""") +
            Event("error", $$$"""{"type":"error","error":{"type":"overloaded_error","message":"Overloaded for {{{Key}}}"}}"""));

        var result = await CreateSut().RunAsync(Gateway("api-key"), CompatibilityCheck.AnthropicStream);

        Assert.Equal(CompatibilityOutcome.Failed, result.Outcome);
        Assert.Equal("error event: overloaded_error: Overloaded for ***", result.Detail);
    }

    [Fact]
    public async Task AnthropicStream_JsonReplyInsteadOfStream_Fails()
    {
        _handler.Respond = _ => Json(HttpStatusCode.OK, """{"type":"message","content":[]}""");

        var result = await CreateSut().RunAsync(Gateway("api-key"), CompatibilityCheck.AnthropicStream);

        Assert.Equal(CompatibilityOutcome.Failed, result.Outcome);
        Assert.StartsWith("HTTP 200 but the reply was not streamed", result.Detail);
    }

    [Theory]
    [InlineData(CompatibilityCheck.OpenAiChat)]
    [InlineData(CompatibilityCheck.AnthropicMessages)]
    [InlineData(CompatibilityCheck.AnthropicStream)]
    public async Task NoResponse_TimesOutAtTheDeadline(CompatibilityCheck check)
    {
        _handler.Respond = null;

        var result = await CreateSut(TimeSpan.FromMilliseconds(200)).RunAsync(Gateway("api-key"), check);

        Assert.Equal(CompatibilityOutcome.Failed, result.Outcome);
        Assert.Null(result.HttpStatus);
        Assert.Equal("timed out after 0.2 s", result.Detail);
    }

    [Fact]
    public async Task CallerCancellation_Propagates()
    {
        _handler.Respond = null;
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => CreateSut().RunAsync(Gateway("api-key"), CompatibilityCheck.AnthropicMessages, cancellation.Token));
    }

    [Theory]
    [InlineData("api-key", CompatibilityCheck.OpenAiChat, "'apiKey'")]
    [InlineData("api-key", CompatibilityCheck.AnthropicStream, "'apiKey'")]
    [InlineData("anthropic-api-key", CompatibilityCheck.AnthropicMessages, "'apiKey'")]
    [InlineData("anthropic-subscription", CompatibilityCheck.AnthropicStream, "'oauthAccessToken'")]
    public async Task MissingCredential_FailsWithoutStatusOrRequest(string providerType, CompatibilityCheck check, string missingKey)
    {
        var gateway = Gateway(providerType, new Dictionary<string, string> { ["baseUrl"] = ThirdPartyUrl });

        var result = await CreateSut().RunAsync(gateway, check);

        Assert.Equal(CompatibilityOutcome.Failed, result.Outcome);
        Assert.Null(result.HttpStatus);
        Assert.Contains(missingKey, result.Detail);
        Assert.Empty(_handler.Requests);
    }

    [Fact]
    public async Task UnreachableHost_FailsWithoutHostDetails()
    {
        _handler.Respond = _ => throw new HttpRequestException(HttpRequestError.NameResolutionError, "No such host is known. (ghostcli.example:443)");

        var result = await CreateSut().RunAsync(Gateway("api-key"), CompatibilityCheck.OpenAiChat);

        Assert.Null(result.HttpStatus);
        Assert.Equal("could not be reached: host name not resolved", result.Detail);
    }

    [Theory]
    [InlineData("api-key", ThirdPartyUrl)]
    [InlineData("anthropic-api-key", ThirdPartyUrl)]
    [InlineData("anthropic-subscription", "http://fake-anthropic:9000")]
    public void ResolveBaseUrl_ReturnsTheUrlTheChecksUse(string providerType, string expected) =>
        Assert.Equal(expected, CreateSut().ResolveBaseUrl(Gateway(providerType, new Dictionary<string, string> { ["baseUrl"] = ThirdPartyUrl })));

    [Theory]
    [InlineData("api-key", null)]
    [InlineData("api-key", "not a url")]
    [InlineData("anthropic-api-key", "not a url")]
    [InlineData("legacy-type", ThirdPartyUrl)]
    public void ResolveBaseUrl_Unresolvable_IsNull(string providerType, string? baseUrl)
    {
        var credentials = baseUrl is null ? new Dictionary<string, string>() : new Dictionary<string, string> { ["baseUrl"] = baseUrl };

        Assert.Null(CreateSut().ResolveBaseUrl(Gateway(providerType, credentials)));
    }

    [Fact]
    public void ResolveBaseUrl_AnthropicApiKeyWithoutBaseUrl_IsTheConfiguredAnthropicUrl() =>
        Assert.Equal("http://fake-anthropic:9000", CreateSut().ResolveBaseUrl(Gateway("anthropic-api-key", new Dictionary<string, string> { ["apiKey"] = Key })));

    private sealed record RecordedRequest(string Url, string? Authorization, string? XApiKey, string? AnthropicVersion, string? Beta, JsonObject? Body);

    /// <summary>Answers with <see cref="Respond"/>; when it is null the request never gets a response.</summary>
    private sealed class ProbeHandler : HttpMessageHandler
    {
        private readonly List<RecordedRequest> _requests = [];

        public Func<HttpRequestMessage, HttpResponseMessage>? Respond { get; set; }

        public IReadOnlyList<RecordedRequest> Requests => _requests;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            _requests.Add(new RecordedRequest(
                request.RequestUri!.ToString(),
                request.Headers.Authorization?.ToString(),
                Header(request, "x-api-key"),
                Header(request, "anthropic-version"),
                Header(request, "anthropic-beta"),
                body is null ? null : JsonNode.Parse(body)!.AsObject()));

            if (Respond is null)
                await Task.Delay(Timeout.Infinite, cancellationToken);

            return Respond!(request);
        }

        private static string? Header(HttpRequestMessage request, string name) =>
            request.Headers.TryGetValues(name, out var values) ? string.Join(",", values) : null;
    }

    /// <summary>Returns <paramref name="prefix"/>, then blocks every read until it is cancelled.</summary>
    private sealed class HangingStream(byte[] prefix) : Stream
    {
        private int _position;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => _position; set => throw new NotSupportedException(); }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_position >= prefix.Length)
                await Task.Delay(Timeout.Infinite, cancellationToken);

            var count = Math.Min(buffer.Length, prefix.Length - _position);
            prefix.AsMemory(_position, count).CopyTo(buffer);
            _position += count;
            return count;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
