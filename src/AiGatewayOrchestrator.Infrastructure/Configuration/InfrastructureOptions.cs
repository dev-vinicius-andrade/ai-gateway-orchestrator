namespace AiGatewayOrchestrator.Infrastructure.Configuration;

public sealed class ApiKeyGatewayOptions
{
    public const string SectionName = "ApiKeyGateway";

    /// <summary>Base URL of the default OpenAI-compatible gateway, used only when models are
    /// listed without a configuration's own credentials (GET /api/models/{providerType}).</summary>
    public string BaseUrl { get; set; } = "https://api.openai.com";

    public string? ApiKey { get; set; }
}

public sealed class AnthropicGatewayOptions
{
    public const string SectionName = "AnthropicGateway";
    public const string DefaultBaseUrl = "https://api.anthropic.com";

    /// <summary>Base URL of the Anthropic API used by every <c>anthropic-subscription</c>
    /// gateway (prompts, model listing and the <c>/v1/messages</c> relay). Overridable so tests
    /// and smoke runs can point everything at a fake server.</summary>
    public string BaseUrl { get; set; } = DefaultBaseUrl;

    /// <summary>Absolute URL of <paramref name="relativePath"/> under <see cref="BaseUrl"/>
    /// (a blank BaseUrl falls back to <see cref="DefaultBaseUrl"/>).</summary>
    public string Url(string relativePath)
    {
        var baseUrl = string.IsNullOrWhiteSpace(BaseUrl) ? DefaultBaseUrl : BaseUrl;
        return $"{baseUrl.TrimEnd('/')}/{relativePath.TrimStart('/')}";
    }

    public bool HasValidBaseUrl() =>
        string.IsNullOrWhiteSpace(BaseUrl)
        || (Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps));
}

public sealed class SummarizationOptions
{
    public const string SectionName = "Summarization";

    public string? BaseUrl { get; set; }
    public string? ApiKey { get; set; }
    public string? Model { get; set; }

    public SummarizationSettings? Resolve()
    {
        if (string.IsNullOrWhiteSpace(BaseUrl)
            || string.IsNullOrWhiteSpace(ApiKey)
            || string.IsNullOrWhiteSpace(Model))
            return null;

        return new SummarizationSettings(BaseUrl, ApiKey, Model);
    }
}

public sealed record SummarizationSettings(string BaseUrl, string ApiKey, string Model);

public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    /// <summary>Apply pending EF Core migrations before the API starts serving requests.</summary>
    public bool MigrateOnStartup { get; set; } = true;
}

public sealed class RoutingHistoryOptions
{
    public const string SectionName = "RoutingHistory";

    /// <summary>How many of the newest routing history entries are kept; older ones are
    /// deleted after each insert. Must be at least 1.</summary>
    public int MaxEntries { get; set; } = 1000;
}

public sealed class DataProtectionKeyStorageOptions
{
    public const string SectionName = "DataProtection";

    /// <summary>Directory holding the Data Protection key ring. When unset the framework
    /// default location is used. Losing these keys makes stored credentials unreadable.</summary>
    public string? KeysPath { get; set; }
}
