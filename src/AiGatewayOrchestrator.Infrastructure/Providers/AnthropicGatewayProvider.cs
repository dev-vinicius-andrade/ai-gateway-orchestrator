using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using AiGatewayOrchestrator.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Infrastructure.Providers;

/// <summary>
/// Sends prompts to the Anthropic Messages API, one HttpRequestMessage per call so
/// per-configuration credentials never touch the shared HttpClient. Subclasses only name the
/// provider type; <see cref="AnthropicAuth"/> decides the auth headers from it. Model listing
/// with credentials asks GET /v1/models with the same auth headers as prompts; without
/// credentials it returns the static known catalog. Both URLs live under the base URL
/// <see cref="AnthropicAuth.ResolveBaseUrl"/> picks (the configured Anthropic API, or an
/// <c>anthropic-api-key</c> gateway's own <c>baseUrl</c> credential).
/// </summary>
internal abstract class AnthropicGatewayProvider(HttpClient http, IOptions<AnthropicGatewayOptions> options) : IGatewayProvider
{
    private const string GatewayName = "Anthropic gateway";
    private const string MessagesPath = "v1/messages";
    private const string ModelsPath = "v1/models?limit=100";
    private const string AnthropicVersion = "2023-06-01";
    private const int DefaultMaxTokens = 8192;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly IReadOnlyList<ModelInfo> KnownModels =
    [
        ToModelInfo("claude-fable-5-2", "Claude Fable 5.2"),
        ToModelInfo("claude-opus-5-5", "Claude Opus 5.5"),
        ToModelInfo("claude-sonnet-5-5", "Claude Sonnet 5.5"),
        ToModelInfo("claude-haiku-5-5", "Claude Haiku 5.5"),
    ];

    public abstract string ProviderType { get; }

    public abstract IReadOnlyList<CredentialField> CredentialFields { get; }

    public bool CanHandle(string providerType) =>
        string.Equals(providerType, ProviderType, StringComparison.OrdinalIgnoreCase);

    public async Task<GatewayResponse> SendPromptAsync(GatewayPrompt prompt, CancellationToken cancellationToken = default)
    {
        using var request = BuildMessagesRequest(prompt);
        var payload = await SendAsync<AnthropicMessagesResponse>(request, cancellationToken);
        return ToGatewayResponse(payload, prompt.ModelId);
    }

    public async Task<IReadOnlyList<ModelInfo>> ListModelsAsync(
        IReadOnlyDictionary<string, string>? credentials,
        CancellationToken cancellationToken = default)
    {
        if (credentials is null)
            return KnownModels;

        using var request = BuildModelsRequest(credentials);
        var payload = await SendAsync<AnthropicModelsResponse>(request, cancellationToken);
        return ToModelInfos(payload);
    }

    private async Task<T?> SendAsync<T>(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            EnsureSuccess(response);

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            return await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions, cancellationToken);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw ProviderRequestException.TimedOut(GatewayName, ex);
        }
        catch (HttpRequestException ex)
        {
            throw ProviderRequestException.Unreachable(GatewayName, ex);
        }
        catch (JsonException ex)
        {
            throw new ProviderRequestException($"{GatewayName} returned an unreadable payload", ex);
        }
    }

    private HttpRequestMessage BuildMessagesRequest(GatewayPrompt prompt)
    {
        var request = CreateAuthenticatedRequest(HttpMethod.Post, GatewayUrl(prompt.Credentials, MessagesPath), prompt.Credentials);
        request.Content = JsonContent.Create(BuildPayload(prompt), options: JsonOptions);
        return request;
    }

    private HttpRequestMessage BuildModelsRequest(IReadOnlyDictionary<string, string> credentials) =>
        CreateAuthenticatedRequest(HttpMethod.Get, GatewayUrl(credentials, ModelsPath), credentials);

    private string GatewayUrl(IReadOnlyDictionary<string, string>? credentials, string relativePath) =>
        AnthropicAuth.Url(options.Value, ProviderType, credentials, relativePath);

    // Prompts and model listing always authenticate the same way.
    private HttpRequestMessage CreateAuthenticatedRequest(HttpMethod method, string uri, IReadOnlyDictionary<string, string>? credentials)
    {
        var request = new HttpRequestMessage(method, uri);
        try
        {
            AnthropicAuth.Apply(request, ProviderType, credentials, []);
        }
        catch
        {
            request.Dispose();
            throw;
        }

        request.Headers.TryAddWithoutValidation("anthropic-version", AnthropicVersion);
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

    // Anthropic takes one system field: every system message (the caller's own prompt plus
    // any failover notice) is kept, in order, separated by a blank line.
    private static string? ExtractSystemPrompt(IReadOnlyList<ChatMessage> messages)
    {
        var systemContents = messages
            .Where(m => string.Equals(m.Role, "system", StringComparison.OrdinalIgnoreCase))
            .Select(m => m.Content)
            .ToList();

        return systemContents.Count == 0 ? null : string.Join("\n\n", systemContents);
    }

    private static void EnsureSuccess(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode)
            return;

        throw ProviderRequestException.FromStatus(GatewayName, response.StatusCode);
    }

    private static GatewayResponse ToGatewayResponse(AnthropicMessagesResponse? payload, string modelId)
    {
        var usage = payload?.Usage?.ToTokenUsage() ?? TokenUsage.None;
        var content = payload?.Content?.FirstOrDefault(c => c.Type == "text")?.Text
            ?? throw new ProviderRequestException($"{GatewayName} returned no text content") { Usage = usage };

        // A blank reply is a failure so the routing engine fails over to the next gateway.
        if (string.IsNullOrWhiteSpace(content))
            throw new ProviderRequestException($"{GatewayName} returned empty content") { Usage = usage };

        return new GatewayResponse(content, payload.Model ?? modelId, payload.Usage?.OutputTokens ?? 0) { Usage = usage };
    }

    private static IReadOnlyList<ModelInfo> ToModelInfos(AnthropicModelsResponse? payload) =>
        payload?.Data?
            .Where(m => !string.IsNullOrWhiteSpace(m.Id))
            .Select(m => ToModelInfo(m.Id!, m.DisplayName))
            .ToList()
        ?? throw new ProviderRequestException($"{GatewayName} returned no model list");

    private static ModelInfo ToModelInfo(string id, string? displayName) =>
        new(id, string.IsNullOrWhiteSpace(displayName) ? id : displayName, AnthropicModelCapabilities.SupportsUltraMode(id));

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

    private sealed record AnthropicModelsResponse(IReadOnlyList<AnthropicModel>? Data);

    private sealed record AnthropicModel(
        string? Id,
        [property: JsonPropertyName("display_name")] string? DisplayName);
}
