using AiGatewayOrchestrator.Application.Configuration;
using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Application.Services;

/// <summary>Process-wide catalog cache (register as a singleton); expiry follows <see cref="TimeProvider"/>.</summary>
public sealed class ModelCatalogCache(TimeProvider timeProvider, IOptions<ModelCatalogOptions> options) : IModelCatalogCache
{
    private readonly Lock _gate = new();
    private Entry? _entry;
    private long _generation;

    public long Generation
    {
        get
        {
            using var scope = _gate.EnterScope();
            return _generation;
        }
    }

    public ModelCatalogResponse? TryGet()
    {
        using var scope = _gate.EnterScope();
        return _entry is { } entry && timeProvider.GetUtcNow() < entry.ExpiresAt ? entry.Catalog : null;
    }

    public void Store(ModelCatalogResponse catalog, long generation)
    {
        ArgumentNullException.ThrowIfNull(catalog);

        using var scope = _gate.EnterScope();
        if (generation != _generation)
            return;

        _entry = new Entry(catalog, timeProvider.GetUtcNow() + options.Value.CacheDuration);
    }

    public void Invalidate()
    {
        using var scope = _gate.EnterScope();
        _entry = null;
        _generation++;
    }

    private sealed record Entry(ModelCatalogResponse Catalog, DateTimeOffset ExpiresAt);
}
