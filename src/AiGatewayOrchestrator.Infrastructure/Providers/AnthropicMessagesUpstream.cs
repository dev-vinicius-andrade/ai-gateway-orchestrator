using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Infrastructure.Providers;

/// <summary>
/// Sends a relayed Messages API request to one Anthropic gateway, authenticated with the
/// gateway's own credential (see <see cref="AnthropicAuth"/>; the client's own key is never
/// forwarded). The body
/// is the client's, with <c>model</c> replaced by the attempt's model (the request's
/// <see cref="UpstreamMessagesRequest.ModelId"/>, else the gateway's primary model) and, for
/// <c>/v1/messages</c>, <c>output_config.effort</c> defaulted to the gateway's effort when the
/// client set none (never for a mapped model, see
/// <see cref="UpstreamMessagesRequest.AddDefaultEffort"/>). The HttpClient has no timeout (registered with an infinite one): the
/// relay enforces first-event and idle timeouts through the cancellation token. A request of a
/// later upstream session generation goes over that generation's own connections
/// (<see cref="UpstreamSessionClients"/>).
/// </summary>
internal sealed class AnthropicMessagesUpstream(
    HttpClient http,
    IOptions<AnthropicGatewayOptions> options,
    UpstreamSessionClients? sessionClients = null) : IAnthropicMessagesUpstream
{
    private const string GatewayName = "Anthropic gateway";
    private const string DefaultAnthropicVersion = "2023-06-01";

    private static readonly JsonSerializerOptions BodySerializerOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public async Task<UpstreamReply> SendAsync(UpstreamMessagesRequest request, CancellationToken cancellationToken = default)
    {
        using var httpRequest = BuildRequest(request);
        var client = sessionClients?.For(request.Gateway.Id, request.SessionGeneration) ?? http;
        var response = await SendRequestAsync(client, httpRequest, cancellationToken);

        if (request.Stream && response.IsSuccessStatusCode)
            return UpstreamReply.Streaming(AnthropicSseReader.ReadAsync(response.Content, CancellationToken.None), response);

        using (response)
            return await ReadCompleteReplyAsync(response, cancellationToken);
    }

    private HttpRequestMessage BuildRequest(UpstreamMessagesRequest request)
    {
        var gateway = request.Gateway;
        var httpRequest = new HttpRequestMessage(
            HttpMethod.Post,
            AnthropicAuth.Url(options.Value, gateway.ProviderType, gateway.Credentials, EndpointPath(request.Endpoint)));
        AnthropicAuth.Apply(httpRequest, gateway.ProviderType, gateway.Credentials, request.Headers.Beta);
        httpRequest.Headers.TryAddWithoutValidation("anthropic-version", ResolveVersion(request.Headers));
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

    private static string ResolveVersion(AnthropicClientHeaders headers) =>
        string.IsNullOrWhiteSpace(headers.Version) ? DefaultAnthropicVersion : headers.Version.Trim();

    /// <summary>A copy of the client body for this gateway; the relay's body is never modified.</summary>
    internal static JsonObject BuildBody(UpstreamMessagesRequest request)
    {
        var body = request.Body.DeepClone().AsObject();
        body["model"] = request.ModelId ?? request.Gateway.ModelId;
        if (request.Endpoint == AnthropicMessagesEndpoint.Messages && request.AddDefaultEffort)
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

    private static async Task<HttpResponseMessage> SendRequestAsync(HttpClient client, HttpRequestMessage request, CancellationToken cancellationToken)
    {
        try
        {
            return await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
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
