using AiGatewayOrchestrator.Application.Configuration;
using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Services;
using Microsoft.Extensions.Options;
using Xunit;

namespace AiGatewayOrchestrator.Application.Tests.Services;

public sealed class ModelCatalogCacheTests
{
    private readonly ManualTimeProvider _time = new(DateTimeOffset.UnixEpoch);
    private readonly ModelCatalogCache _cache;

    public ModelCatalogCacheTests() =>
        _cache = new ModelCatalogCache(_time, Options.Create(new ModelCatalogOptions()));

    [Fact]
    public void TryGet_Empty_ReturnsNull() => Assert.Null(_cache.TryGet());

    [Fact]
    public void TryGet_JustBeforeExpiry_ReturnsStoredCatalog()
    {
        var catalog = new ModelCatalogResponse();
        _cache.Store(catalog, _cache.Generation);
        _time.Advance(TimeSpan.FromMinutes(10) - TimeSpan.FromTicks(1));

        Assert.Same(catalog, _cache.TryGet());
    }

    [Fact]
    public void TryGet_AtExpiry_ReturnsNull()
    {
        _cache.Store(new ModelCatalogResponse(), _cache.Generation);
        _time.Advance(TimeSpan.FromMinutes(10));

        Assert.Null(_cache.TryGet());
    }

    [Fact]
    public void Invalidate_DropsStoredCatalog()
    {
        _cache.Store(new ModelCatalogResponse(), _cache.Generation);

        _cache.Invalidate();

        Assert.Null(_cache.TryGet());
    }

    [Fact]
    public void Store_WithGenerationReadBeforeInvalidate_IsIgnored()
    {
        var generation = _cache.Generation;
        _cache.Invalidate();

        _cache.Store(new ModelCatalogResponse(), generation);

        Assert.Null(_cache.TryGet());
    }
}
