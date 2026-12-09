using System.Net.Http.Headers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Infrastructure.Providers;

/// <summary>
/// Sends a relayed Messages API request to one <c>anthropic-subscription</c> gateway with the
/// gateway's OAuth token as a Bearer token (the client's own key is never forwarded). The body
/// is the client's, with <c>model</c> replaced by the gateway's model and, for
/// <c>/v1/messages</c>, <c>output_config.effort</c> defaulted to the gateway's effort when the
/// client set none. The HttpClient has no timeout (registered with an infinite one): the
/// relay enforces first-event and idle timeouts through the cancellation token.
/// </summary>
internal sealed class AnthropicMessagesUpstream(HttpClient http, IOptions<AnthropicGatewayOptions> options) : IAnthropicMessagesUpstream
{
    private const string GatewayName = "Anthropic gateway";
    private const string OAuthTokenKey = "oauthAccessToken";
    private const string DefaultAnthropicVersion = "2023-06-01";
    private const string OAuthBeta = "oauth-2025-04-20";

    private static readonly JsonSerializerOptions BodySerializerOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public async Task<UpstreamReply> SendAsync(UpstreamMessagesRequest request, CancellationToken cancellationToken = default)
    {
        using var httpRequest = BuildRequest(request);
        var response = await SendRequestAsync(httpRequest, cancellationToken);

        if (request.Stream && response.IsSuccessStatusCode)
            return UpstreamReply.Streaming(AnthropicSseReader.ReadAsync(response.Content, CancellationToken.None), response);

        using (response)
            return await ReadCompleteReplyAsync(response, cancellationToken);
    }

    private HttpRequestMessage BuildRequest(UpstreamMessagesRequest request)
    {
        var httpRequest = new HttpRequestMessage(HttpMethod.Post, options.Value.Url(EndpointPath(request.Endpoint)));
        httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ResolveToken(request.Gateway));
        httpRequest.Headers.TryAddWithoutValidation("anthropic-version", ResolveVersion(request.Headers));
        httpRequest.Headers.TryAddWithoutValidation("anthropic-beta", MergeBetas(request.Headers.Beta));
        httpRequest.Content = new StringContent(
            BuildBody(request).ToJsonString(BodySerializerOptions),
            Encoding.UTF8,
            "application/json");
        return httpRequest;
    }

    private static string EndpointPath(AnthropicMessagesEndpoint endpoint) => endpoint switch
    {
        AnthropicMessagesEndpoint.Messages => "v1/messages",
        AnthropicMessagesEndpoint.CountTokens => "v1/messages/count_tokens",
        _ => throw new ArgumentOutOfRangeException(nameof(endpoint), endpoint, "Unknown Messages endpoint."),
    };

    private static string ResolveToken(GatewayConfiguration gateway) =>
        gateway.Credentials.TryGetValue(OAuthTokenKey, out var token) && !string.IsNullOrWhiteSpace(token)
            ? token
            : throw new ProviderRequestException($"Missing '{OAuthTokenKey}' credential for the Anthropic subscription gateway");

    private static string ResolveVersion(AnthropicClientHeaders headers) =>
        string.IsNullOrWhiteSpace(headers.Version) ? DefaultAnthropicVersion : headers.Version.Trim();

    /// <summary>The client's betas (each header value may itself be comma-joined) plus the OAuth beta, deduplicated in order.</summary>
    internal static string MergeBetas(IEnumerable<string> clientBetas) =>
        string.Join(",", clientBetas
            .SelectMany(value => value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Append(OAuthBeta)
            .Distinct(StringComparer.OrdinalIgnoreCase));

    /// <summary>A copy of the client body for this gateway; the relay's body is never modified.</summary>
    internal static JsonObject BuildBody(UpstreamMessagesRequest request)
    {
        var body = request.Body.DeepClone().AsObject();
        body["model"] = request.Gateway.ModelId;
        if (request.Endpoint == AnthropicMessagesEndpoint.Messages)
            DefaultEffort(body, request.Gateway.EffortLevel.Value);

        return body;
    }

    // count_tokens is left without output_config: it is a generation setting the endpoint does not take.
    private static void DefaultEffort(JsonObject body, string effort)
    {
        if (body["output_config"] is null)
            body["output_config"] = new JsonObject();

        if (body["output_config"] is JsonObject outputConfig && outputConfig["effort"] is null)
            outputConfig["effort"] = effort;
    }

    private async Task<HttpResponseMessage> SendRequestAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        try
        {
            return await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw ProviderRequestException.TimedOut(GatewayName, ex);
        }
        catch (HttpRequestException ex)
        {
            throw ProviderRequestException.Unreachable(GatewayName, ex);
        }
    }

    private static async Task<UpstreamReply> ReadCompleteReplyAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            return UpstreamReply.Completed((int)response.StatusCode, body, response.Content.Headers.ContentType?.ToString());
        }
        catch (HttpRequestException ex)
        {
            throw ProviderRequestException.Unreachable(GatewayName, ex);
        }
        catch (IOException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw ProviderRequestException.Unreachable(GatewayName, ex);
        }
    }
}
