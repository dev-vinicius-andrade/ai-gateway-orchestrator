using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using AiGatewayOrchestrator.Application.Exceptions;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Infrastructure.Configuration;
using AiGatewayOrchestrator.Infrastructure.Providers;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Infrastructure.Compatibility;

/// <summary>
/// Probes a gateway with its own stored credentials, one check per call, each with its own
/// deadline (<see cref="GatewayCompatibilityOptions.CheckTimeout"/>) linked to the caller's
/// token; the HttpClient itself has no timeout. Anthropic gateways are addressed and
/// authenticated exactly as the /v1/messages relay does it (<see cref="AnthropicAuth"/>);
/// <c>api-key</c> gateways are probed at their own <c>baseUrl</c>, with the key sent both as
/// <c>x-api-key</c> and as a Bearer token for the Anthropic checks. Every detail goes through
/// <see cref="CompatibilityText"/>, which masks the stored secrets.
/// </summary>
internal sealed class HttpGatewayCompatibilityProbe(
    HttpClient http,
    IOptions<AnthropicGatewayOptions> anthropicOptions,
    IOptions<GatewayCompatibilityOptions> options) : IGatewayCompatibilityProbe
{
    private const string Prompt = "Reply with the single word: ok";
    private const int MaxTokens = 16;
    private const string AnthropicVersion = "2023-06-01";
    private const string ChatCompletionsPath = "v1/chat/completions";
    private const string MessagesPath = "v1/messages";

    private TimeSpan Deadline => options.Value.CheckTimeout;

    public string? ResolveBaseUrl(GatewayConfiguration gateway)
    {
        try
        {
            return ResolveBaseUrlOrThrow(gateway);
        }
        catch (ProviderRequestException)
        {
            return null;
        }
    }

    public async Task<CompatibilityCheckResult> RunAsync(
        GatewayConfiguration gateway,
        CompatibilityCheck check,
        CancellationToken cancellationToken = default)
    {
        var started = Stopwatch.GetTimestamp();
        var result = await RunWithinDeadlineAsync(gateway, check, cancellationToken);
        return result with
        {
            DurationMs = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds,
            Detail = CompatibilityText.Clean(result.Detail, SecretsOf(gateway)),
        };
    }

    private string? ResolveBaseUrlOrThrow(GatewayConfiguration gateway) => gateway.ProviderType switch
    {
        var type when ApiKeyProviderType.Is(type) => ApiKeyGatewayProvider.ResolveBaseUrl(gateway.Credentials),
        var type when AnthropicProviderTypes.IsAnthropic(type) => AnthropicAuth.ResolveBaseUrl(anthropicOptions.Value, type, gateway.Credentials),
        _ => null,
    };

    private async Task<CompatibilityCheckResult> RunWithinDeadlineAsync(
        GatewayConfiguration gateway,
        CompatibilityCheck check,
        CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(Deadline);
        try
        {
            return await RunCheckAsync(gateway, check, deadline.Token, cancellationToken);
        }
        catch (ProviderRequestException ex)
        {
            return CompatibilityCheckResult.Failed(check, httpStatus: null, ex.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return CompatibilityCheckResult.Failed(check, httpStatus: null, $"timed out after {DeadlineText()}");
        }
        catch (HttpRequestException ex)
        {
            return CompatibilityCheckResult.Failed(check, httpStatus: null, DescribeUnreachable(ex.HttpRequestError));
        }
        catch (IOException) when (!cancellationToken.IsCancellationRequested)
        {
            return CompatibilityCheckResult.Failed(check, httpStatus: null, "connection lost while reading the reply");
        }
    }

    private Task<CompatibilityCheckResult> RunCheckAsync(
        GatewayConfiguration gateway,
        CompatibilityCheck check,
        CancellationToken deadline,
        CancellationToken cancellationToken) => check switch
    {
        CompatibilityCheck.OpenAiChat => CheckOpenAiChatAsync(gateway, deadline),
        CompatibilityCheck.AnthropicMessages => CheckAnthropicMessagesAsync(gateway, deadline),
        CompatibilityCheck.AnthropicStream => CheckAnthropicStreamAsync(gateway, deadline, cancellationToken),
        _ => throw new ArgumentOutOfRangeException(nameof(check), check, "Unknown compatibility check."),
    };

    private async Task<CompatibilityCheckResult> CheckOpenAiChatAsync(GatewayConfiguration gateway, CancellationToken deadline)
    {
        using var request = OpenAiChatRequest(gateway);
        using var response = await http.SendAsync(request, deadline);
        var status = (int)response.StatusCode;
        var body = await response.Content.ReadAsStringAsync(deadline);

        if (!response.IsSuccessStatusCode)
            return CompatibilityCheckResult.Failed(CompatibilityCheck.OpenAiChat, status, CompatibilityText.DescribeHttpError(status, body, SecretsOf(gateway), DiagnosticHeaders(response)));

        return CompatibilityText.TryParse(body) is JsonObject completion && completion["choices"] is JsonArray choices
            ? CompatibilityCheckResult.Passed(CompatibilityCheck.OpenAiChat, status, CompatibilityText.Replied(ChatCompletionText(choices), SecretsOf(gateway)))
            : CompatibilityCheckResult.Failed(CompatibilityCheck.OpenAiChat, status, $"HTTP {status} but the body is not a chat completion: {CompatibilityText.Snippet(body, SecretsOf(gateway))}");
    }

    private async Task<CompatibilityCheckResult> CheckAnthropicMessagesAsync(GatewayConfiguration gateway, CancellationToken deadline)
    {
        using var request = AnthropicRequest(gateway, stream: false);
        using var response = await http.SendAsync(request, deadline);
        var status = (int)response.StatusCode;
        var body = await response.Content.ReadAsStringAsync(deadline);

        if (!response.IsSuccessStatusCode)
            return CompatibilityCheckResult.Failed(CompatibilityCheck.AnthropicMessages, status, CompatibilityText.DescribeHttpError(status, body, SecretsOf(gateway), DiagnosticHeaders(response)))
                with { RefusedOutsideClaudeCode = IsRefusedOutsideClaudeCode(gateway, response, body) };

        return CompatibilityText.TryParse(body) is JsonObject message && CompatibilityText.StringOf(message["type"]) == "message"
            ? CompatibilityCheckResult.Passed(CompatibilityCheck.AnthropicMessages, status, CompatibilityText.Replied(AnthropicMessageText(message), SecretsOf(gateway)))
            : CompatibilityCheckResult.Failed(CompatibilityCheck.AnthropicMessages, status, $"HTTP {status} but the body is not an Anthropic message: {CompatibilityText.Snippet(body, SecretsOf(gateway))}");
    }

    private async Task<CompatibilityCheckResult> CheckAnthropicStreamAsync(
        GatewayConfiguration gateway,
        CancellationToken deadline,
        CancellationToken cancellationToken)
    {
        using var request = AnthropicRequest(gateway, stream: true);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline);
        var status = (int)response.StatusCode;

        if (!response.IsSuccessStatusCode || IsJson(response.Content.Headers.ContentType))
            return await DescribeUnstreamedReplyAsync(gateway, response, deadline);

        var observation = new AnthropicStreamObservation();
        var end = await ObserveStreamAsync(response.Content, observation, deadline, cancellationToken);
        return observation.IsComplete
            ? CompatibilityCheckResult.Passed(CompatibilityCheck.AnthropicStream, status, CompatibilityText.Replied(observation.Text, SecretsOf(gateway)))
            : CompatibilityCheckResult.Failed(CompatibilityCheck.AnthropicStream, status, observation.DescribeFailure(end, DeadlineText()));
    }

    // An error status, or a 200 that answered with one JSON document instead of an event stream.
    private static async Task<CompatibilityCheckResult> DescribeUnstreamedReplyAsync(
        GatewayConfiguration gateway,
        HttpResponseMessage response,
        CancellationToken deadline)
    {
        var status = (int)response.StatusCode;
        var body = await response.Content.ReadAsStringAsync(deadline);
        var detail = response.IsSuccessStatusCode
            ? $"HTTP {status} but the reply was not streamed: {CompatibilityText.Snippet(body, SecretsOf(gateway))}"
            : CompatibilityText.DescribeHttpError(status, body, SecretsOf(gateway), DiagnosticHeaders(response));
        return CompatibilityCheckResult.Failed(CompatibilityCheck.AnthropicStream, status, detail)
            with { RefusedOutsideClaudeCode = IsRefusedOutsideClaudeCode(gateway, response, body) };
    }

    // Anthropic refuses subscription OAuth tokens on requests that are not Claude Code's own with a
    // bare 429 rate_limit_error. A real subscription usage limit is also a 429 but carries the
    // anthropic-ratelimit-unified-* headers, so their absence tells the two apart.
    internal static bool IsRefusedOutsideClaudeCode(GatewayConfiguration gateway, HttpResponseMessage response, string body) =>
        string.Equals(gateway.ProviderType, AnthropicProviderTypes.Subscription, StringComparison.OrdinalIgnoreCase)
        && (int)response.StatusCode == 429
        && CompatibilityText.TryParse(body) is JsonObject json
        && json["error"] is JsonObject error
        && CompatibilityText.StringOf(error["type"]) == "rate_limit_error"
        && !response.Headers.Any(header => header.Key.StartsWith("anthropic-ratelimit-unified-", StringComparison.OrdinalIgnoreCase));

    // Reads until message_stop / an error event, the end of the stream, the deadline or a broken
    // connection; how it stopped is part of the failure detail. Only the caller's own
    // cancellation propagates.
    private static async Task<StreamEnd> ObserveStreamAsync(
        HttpContent content,
        AnthropicStreamObservation observation,
        CancellationToken deadline,
        CancellationToken cancellationToken)
    {
        try
        {
            await ReadUntilFinishedAsync(content, observation, deadline);
            return observation.IsFinished ? StreamEnd.Finished : StreamEnd.Ended;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return StreamEnd.TimedOut;
        }
        catch (UpstreamStreamInterruptedException)
        {
            return StreamEnd.ConnectionLost;
        }
    }

    private static async Task ReadUntilFinishedAsync(HttpContent content, AnthropicStreamObservation observation, CancellationToken deadline)
    {
        await using var events = AnthropicSseReader.ReadAsync(content, deadline).GetAsyncEnumerator(deadline);
        while (!observation.IsFinished && await events.MoveNextAsync())
            observation.Observe(events.Current);
    }

    private static HttpRequestMessage OpenAiChatRequest(GatewayConfiguration gateway)
    {
        var url = AnthropicGatewayOptions.Join(ApiKeyGatewayProvider.ResolveBaseUrl(gateway.Credentials), ChatCompletionsPath);
        var apiKey = ApiKeyGatewayProvider.ResolveApiKey(gateway.Credentials);
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonBody(PromptBody(gateway.ModelId)) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        return request;
    }

    private HttpRequestMessage AnthropicRequest(GatewayConfiguration gateway, bool stream)
    {
        var body = PromptBody(gateway.ModelId);
        if (stream)
            body["stream"] = true;

        var request = new HttpRequestMessage(HttpMethod.Post, AnthropicUrl(gateway)) { Content = JsonBody(body) };
        try
        {
            AuthenticateAnthropic(request, gateway);
        }
        catch
        {
            request.Dispose();
            throw;
        }

        request.Headers.TryAddWithoutValidation("anthropic-version", AnthropicVersion);
        return request;
    }

    private string AnthropicUrl(GatewayConfiguration gateway) =>
        ApiKeyProviderType.Is(gateway.ProviderType)
            ? AnthropicGatewayOptions.Join(ApiKeyGatewayProvider.ResolveBaseUrl(gateway.Credentials), MessagesPath)
            : AnthropicAuth.Url(anthropicOptions.Value, gateway.ProviderType, gateway.Credentials, MessagesPath);

    // Anthropic types authenticate exactly as the relay does; an api-key gateway is a
    // third-party service, so its key goes in both headers.
    private static void AuthenticateAnthropic(HttpRequestMessage request, GatewayConfiguration gateway)
    {
        if (ApiKeyProviderType.Is(gateway.ProviderType))
        {
            AnthropicAuth.ApplyThirdPartyKey(request, ApiKeyGatewayProvider.ResolveApiKey(gateway.Credentials));
            return;
        }

        AnthropicAuth.Apply(request, gateway.ProviderType, gateway.Credentials, []);
    }

    private static JsonObject PromptBody(string modelId) =>
        new()
        {
            ["model"] = modelId,
            ["max_tokens"] = MaxTokens,
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = Prompt }),
        };

    private static StringContent JsonBody(JsonObject body) =>
        new(body.ToJsonString(), Encoding.UTF8, "application/json");

    private static string? ChatCompletionText(JsonArray choices) =>
        choices.FirstOrDefault() is JsonObject choice && choice["message"] is JsonObject message
            ? CompatibilityText.StringOf(message["content"])
            : null;

    private static string? AnthropicMessageText(JsonObject message) =>
        message["content"] is JsonArray content
            ? content.OfType<JsonObject>().Select(block => CompatibilityText.StringOf(block["text"])).FirstOrDefault(text => text is not null)
            : null;

    // Non-secret response headers that explain a refusal (rate limits, subscription usage
    // windows) and the request id Anthropic support asks for; null when none were sent.
    private static readonly string[] DiagnosticHeaderNames =
    [
        "retry-after",
        "anthropic-ratelimit-unified-status",
        "anthropic-ratelimit-unified-reset",
        "anthropic-ratelimit-unified-representative-claim",
        "anthropic-ratelimit-requests-remaining",
        "anthropic-ratelimit-tokens-remaining",
        "x-should-retry",
        "request-id",
    ];

    internal static string? DiagnosticHeaders(HttpResponseMessage response)
    {
        var parts = DiagnosticHeaderNames
            .Select(name => response.Headers.TryGetValues(name, out var values) ? $"{name}: {string.Join(",", values)}" : null)
            .OfType<string>()
            .ToList();
        return parts.Count == 0 ? null : string.Join("; ", parts);
    }

    private static bool IsJson(MediaTypeHeaderValue? contentType) =>
        string.Equals(contentType?.MediaType, "application/json", StringComparison.OrdinalIgnoreCase);

    // Every stored credential value except the (non-secret) base URL.
    private static IReadOnlyList<string> SecretsOf(GatewayConfiguration gateway) =>
        gateway.Credentials
            .Where(entry => entry.Key != AnthropicAuth.BaseUrlKey && !string.IsNullOrWhiteSpace(entry.Value))
            .Select(entry => entry.Value)
            .ToList();

    private static string DescribeUnreachable(HttpRequestError error) => error switch
    {
        HttpRequestError.NameResolutionError => "could not be reached: host name not resolved",
        HttpRequestError.ConnectionError => "could not be reached: connection refused or failed",
        HttpRequestError.SecureConnectionError => "could not be reached: TLS handshake failed",
        HttpRequestError.ResponseEnded => "connection closed before a complete reply",
        _ => "could not be reached",
    };

    private string DeadlineText() =>
        $"{Deadline.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture)} s";
}
