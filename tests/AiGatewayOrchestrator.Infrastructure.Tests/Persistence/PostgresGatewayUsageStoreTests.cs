using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using AiGatewayOrchestrator.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AiGatewayOrchestrator.Infrastructure.Tests.Persistence;

/// <summary>Runs on a database file, so every context has a connection of its own.</summary>
public sealed class PostgresGatewayUsageStoreTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid Gateway = Guid.NewGuid();

    private readonly string _file = Path.Combine(Path.GetTempPath(), $"usage-{Guid.NewGuid():N}.db");
    private readonly DbContextOptions<GatewayDbContext> _options;
    private readonly GatewayDbContext _context;

    public PostgresGatewayUsageStoreTests()
    {
        _options = new DbContextOptionsBuilder<GatewayDbContext>()
            .UseSqlite(new SqliteConnectionStringBuilder { DataSource = _file, Pooling = false }.ToString())
            .Options;
        _context = new GatewayDbContext(_options);
        _context.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _context.Dispose();
        File.Delete(_file);
    }

    private PostgresGatewayUsageStore CreateStore() => new(_context);

    private static GatewayUsage Usage(DateTimeOffset at, string modelId = "claude-a", string name = "G", long input = 1) =>
        new(at, Gateway, name, modelId, 1, input, 20, 300, 4000);

    [Fact]
    public async Task AddAsync_FirstUsage_RoundTripsEveryField()
    {
        var usage = Usage(Now);

        await CreateStore().AddAsync(usage);

        Assert.Equal(usage, Assert.Single(await CreateStore().GetAsync(UsagePeriod.Last(1, Now))));
    }

    [Fact]
    public async Task AddAsync_SameDayGatewayAndModel_Accumulates()
    {
        await CreateStore().AddAsync(Usage(Now, input: 3_000_000_000));
        await CreateStore().AddAsync(Usage(Now.AddHours(1), input: 3_000_000_000));

        var stored = Assert.Single(await CreateStore().GetAsync(UsagePeriod.Last(1, Now)));
        Assert.Equal(new GatewayUsage(Now.AddHours(1), Gateway, "G", "claude-a", 2, 6_000_000_000, 40, 600, 8000), stored);
    }

    [Fact]
    public async Task AddAsync_KeepsDaysGatewaysAndModelsApart()
    {
        await CreateStore().AddAsync(Usage(Now));
        await CreateStore().AddAsync(Usage(Now.AddDays(-1)));
        await CreateStore().AddAsync(Usage(Now, modelId: "claude-b"));
        await CreateStore().AddAsync(Usage(Now) with { GatewayId = Guid.NewGuid() });

        var stored = await CreateStore().GetAsync(UsagePeriod.Last(7, Now));

        Assert.Equal(4, stored.Count);
        Assert.All(stored, usage => Assert.Equal(1, usage.Requests));
    }

    [Fact]
    public async Task AddAsync_ConcurrentIncrements_NoneIsLost()
    {
        const int writers = 8;
        const int incrementsEach = 10;

        await Task.WhenAll(Enumerable.Range(0, writers).Select(_ => Task.Run(async () =>
        {
            for (var index = 0; index < incrementsEach; index++)
            {
                await using var context = new GatewayDbContext(_options);
                await new PostgresGatewayUsageStore(context).AddAsync(Usage(Now));
            }
        })));

        var stored = Assert.Single(await CreateStore().GetAsync(UsagePeriod.Last(1, Now)));
        Assert.Equal((80L, 80L, 1600L, 24_000L, 320_000L), (stored.Requests, stored.InputTokens, stored.CacheReadTokens, stored.CacheWriteTokens, stored.OutputTokens));
    }

    [Fact]
    public async Task AddAsync_RenamedGateway_StoresTheNewName()
    {
        await CreateStore().AddAsync(Usage(Now, name: "Old"));
        await CreateStore().AddAsync(Usage(Now.AddMinutes(1), name: "New"));

        var stored = Assert.Single(await CreateStore().GetAsync(UsagePeriod.Last(1, Now)));
        Assert.Equal(("New", 2L), (stored.GatewayName, stored.Requests));
    }

    [Fact]
    public async Task GetAsync_IncludesTheFirstAndLastDayOnly()
    {
        var midnight = new DateTimeOffset(2026, 12, 25, 0, 0, 0, TimeSpan.Zero);
        await CreateStore().AddAsync(Usage(midnight.AddDays(1), "tomorrow"));
        await CreateStore().AddAsync(Usage(midnight.AddDays(1).AddTicks(-10), "today"));
        await CreateStore().AddAsync(Usage(midnight.AddDays(-6), "first day"));
        await CreateStore().AddAsync(Usage(midnight.AddDays(-6).AddTicks(-10), "too old"));

        var stored = await CreateStore().GetAsync(UsagePeriod.Last(7, Now));

        Assert.Equal(["first day", "today"], stored.Select(usage => usage.ModelId).Order());
    }

    // The gateway id matches no configuration: there is no foreign key.
    [Fact]
    public async Task DeletedGateway_KeepsItsUsage()
    {
        await CreateStore().AddAsync(Usage(Now, name: "Gone"));

        Assert.Empty(await _context.GatewayConfigurations.ToListAsync());
        Assert.Equal("Gone", Assert.Single(await CreateStore().GetAsync(UsagePeriod.Last(1, Now))).GatewayName);
    }
}
