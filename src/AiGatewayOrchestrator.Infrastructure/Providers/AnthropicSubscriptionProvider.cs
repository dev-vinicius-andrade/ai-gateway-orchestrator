using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;

namespace AiGatewayOrchestrator.Infrastructure.Providers;

/// <summary>
/// Sends prompts to Anthropic through the OAuth flow (Bearer token from the Claude OAuth
/// exchange), one HttpRequestMessage per prompt so per-configuration credentials never
/// touch the shared HttpClient.
/// </summary>
internal sealed class AnthropicSubscriptionProvider(HttpClient http) : IGatewayProvider
{
    private const string OAuthTokenKey = "oauthAccessToken";
    private const string MessagesUrl = "https://api.anthropic.com/v1/messages";
    private const string AnthropicVersion = "2023-06-01";
    private const int DefaultMaxTokens = 8192;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly IReadOnlyList<ModelInfo> KnownModels =
    [
        new ModelInfo("claude-sonnet-4-5", "Claude Sonnet 4.5", SupportsUltraMode: false),
        new ModelInfo("claude-opus-4-5", "Claude Opus 4.5", SupportsUltraMode: true),
        new ModelInfo("claude-haiku-4-5", "Claude Haiku 4.5", SupportsUltraMode: false),
    ];

    public bool CanHandle(string providerType) =>
        string.Equals(providerType, "anthropic-subscription", StringComparison.OrdinalIgnoreCase);

    public async Task<GatewayResponse> SendPromptAsync(GatewayPrompt prompt, CancellationToken cancellationToken = default)
    {
        var request = BuildRequest(prompt);

        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            EnsureSuccess(response);

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var payload = await JsonSerializer.DeserializeAsync<AnthropicMessagesResponse>(stream, JsonOptions, cancellationToken);
            return ToGatewayResponse(payload, prompt.ModelId);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ProviderRequestException("Anthropic gateway request timed out", ex);
        }
    }

    // Credentials are per-configuration and ListModelsAsync carries none, so the known
    // Anthropic catalog stays static (models are stable for subscription accounts).
    public Task<IReadOnlyList<ModelInfo>> ListModelsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(KnownModels);

    private static HttpRequestMessage BuildRequest(GatewayPrompt prompt)
    {
        var token = prompt.Credentials?.TryGetValue(OAuthTokenKey, out var oauthToken) is true
            ? oauthToken
            : throw new ProviderRequestException($"Missing '{OAuthTokenKey}' credential for the Anthropic subscription gateway");

        var request = new HttpRequestMessage(HttpMethod.Post, MessagesUrl);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.TryAddWithoutValidation("anthropic-version", AnthropicVersion);
        request.Content = JsonContent.Create(BuildPayload(prompt), options: JsonOptions);
        return request;
    }

    private static AnthropicMessagesRequest BuildPayload(GatewayPrompt prompt)
    {
        var system = ExtractSystemPrompt(prompt.Messages);
        var messages = prompt.Messages
            .Where(m => !string.Equals(m.Role, "system", StringComparison.OrdinalIgnoreCase))
            .Select(m => new AnthropicMessage(m.Role, m.Content))
            .ToList();

        return new AnthropicMessagesRequest(
            prompt.ModelId,
            DefaultMaxTokens,
            BuildEffortConfig(prompt.EffortLevel),
            system,
            messages);
    }

    // Effort mapping (documented contract): low -> low, medium -> medium,
    // high -> high, max -> max, passed as output_config.effort.
    private static AnthropicEffortConfig BuildEffortConfig(EffortLevel effortLevel) =>
        new(effortLevel.Value);

    private static string? ExtractSystemPrompt(IReadOnlyList<ChatMessage> messages) =>
        messages.FirstOrDefault(m => string.Equals(m.Role, "system", StringComparison.OrdinalIgnoreCase))?.Content;

    private static void EnsureSuccess(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode)
            return;

        throw new ProviderRequestException(
            $"Anthropic gateway returned {(int)response.StatusCode} ({response.StatusCode})");
    }

    private static GatewayResponse ToGatewayResponse(AnthropicMessagesResponse? payload, string modelId)
    {
        var content = payload?.Content?.FirstOrDefault(c => c.Type == "text")?.Text
            ?? throw new ProviderRequestException("Anthropic gateway returned no text content");

        return new GatewayResponse(content, payload.Model ?? modelId, payload.Usage?.OutputTokens ?? 0);
    }

    private sealed record AnthropicMessagesRequest(
        string Model,
        [property: JsonPropertyName("max_tokens")] int MaxTokens,
        [property: JsonPropertyName("output_config")] AnthropicEffortConfig OutputConfig,
        string? System,
        IReadOnlyList<AnthropicMessage> Messages);

    private sealed record AnthropicEffortConfig(string Effort);

    private sealed record AnthropicMessage(string Role, string Content);

    private sealed record AnthropicMessagesResponse(
        string? Model,
        IReadOnlyList<AnthropicContentBlock>? Content,
        AnthropicUsage? Usage);

    private sealed record AnthropicContentBlock(string Type, string? Text);

    private sealed record AnthropicUsage([property: JsonPropertyName("output_tokens")] int? OutputTokens);
}
