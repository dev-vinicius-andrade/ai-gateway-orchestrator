namespace AiGatewayOrchestrator.Application.Configuration;

/// <summary>
/// Configuration section <c>ModelCatalog</c>: limits of <c>GET /api/models/catalog</c>.
/// </summary>
public sealed class ModelCatalogOptions
{
    public const string SectionName = "ModelCatalog";

    /// <summary>How long one gateway may take to list its models before its group reports a timeout. Default 10 s.</summary>
    public TimeSpan GatewayTimeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>How long a built catalog is served from memory. Default 10 minutes.</summary>
    public TimeSpan CacheDuration { get; set; } = TimeSpan.FromMinutes(10);

    public bool IsValid() => GatewayTimeout > TimeSpan.Zero && CacheDuration >= TimeSpan.Zero;
}
