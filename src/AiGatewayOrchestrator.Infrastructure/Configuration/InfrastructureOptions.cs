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
    /// gateway and every <c>anthropic-api-key</c> gateway without its own <c>baseUrl</c>
    /// credential (prompts, model listing and the <c>/v1/messages</c> relay). Overridable so tests
    /// and smoke runs can point everything at a fake server.</summary>
    public string BaseUrl { get; set; } = DefaultBaseUrl;

    /// <summary><see cref="BaseUrl"/>, or <see cref="DefaultBaseUrl"/> when it is blank.</summary>
    public string ResolveBaseUrl() => string.IsNullOrWhiteSpace(BaseUrl) ? DefaultBaseUrl : BaseUrl;

    /// <summary>Absolute URL of <paramref name="relativePath"/> under <see cref="BaseUrl"/>
    /// (a blank BaseUrl falls back to <see cref="DefaultBaseUrl"/>).</summary>
    public string Url(string relativePath) => Join(ResolveBaseUrl(), relativePath);

    /// <summary><paramref name="relativePath"/> under <paramref name="baseUrl"/>, with exactly one slash between them.</summary>
    public static string Join(string baseUrl, string relativePath) =>
        $"{baseUrl.TrimEnd('/')}/{relativePath.TrimStart('/')}";

    public bool HasValidBaseUrl() =>
        string.IsNullOrWhiteSpace(BaseUrl)
        || (Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps));
}

public sealed class GatewayCompatibilityOptions
{
    public const string SectionName = "GatewayCompatibility";

    /// <summary>Deadline of each compatibility check (POST
    /// /api/gateway-configurations/{id}/compatibility); the checks run one after another.</summary>
    public TimeSpan CheckTimeout { get; set; } = TimeSpan.FromSeconds(90);

    /// <summary>Test <c>anthropic-subscription</c> gateways by running the official Claude Code
    /// CLI with the stored token, when it is installed (Anthropic refuses hand-made requests
    /// with a subscription token). False keeps the plain HTTP checks.</summary>
    public bool UseClaudeCodeCli { get; set; } = true;

    /// <summary>The Claude Code CLI executable: a name looked up on PATH, or a path.</summary>
    public string ClaudeCodeCliPath { get; set; } = "claude";

    /// <summary>Deadline of one Claude Code CLI run (start-up included).</summary>
    public TimeSpan ClaudeCodeCliTimeout { get; set; } = TimeSpan.FromSeconds(90);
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
