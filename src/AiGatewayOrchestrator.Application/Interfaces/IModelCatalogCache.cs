using AiGatewayOrchestrator.Application.DTOs;

namespace AiGatewayOrchestrator.Application.Interfaces;

/// <summary>
/// The single in-memory copy of the model catalog. Every gateway write calls
/// <see cref="Invalidate"/>; a catalog built from data read before an invalidation is not stored.
/// </summary>
public interface IModelCatalogCache
{
    /// <summary>Changes on every <see cref="Invalidate"/>; read it before building a catalog and pass it to <see cref="Store"/>.</summary>
    long Generation { get; }

    /// <summary>The cached catalog, or null when none is stored or it expired.</summary>
    ModelCatalogResponse? TryGet();

    /// <summary>Stores <paramref name="catalog"/> unless the cache was invalidated since <paramref name="generation"/> was read.</summary>
    void Store(ModelCatalogResponse catalog, long generation);

    void Invalidate();
}
