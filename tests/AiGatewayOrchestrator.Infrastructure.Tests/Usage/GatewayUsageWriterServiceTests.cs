using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Services.Usage;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using AiGatewayOrchestrator.Infrastructure.Usage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AiGatewayOrchestrator.Infrastructure.Tests.Usage;

public sealed class GatewayUsageWriterServiceTests : IDisposable
{
    private readonly FakeUsageStore _store = new();
    private readonly ServiceProvider _services;
    private readonly GatewayUsageChannel _channel = new(TimeProvider.System, NullLogger<GatewayUsageChannel>.Instance);
    private readonly GatewayConfiguration _gateway =
        GatewayConfiguration.Create("G", "api-key", Priority.From(1), "m", EffortLevel.High, false, new Dictionary<string, string>());

    public GatewayUsageWriterServiceTests()
    {
        var services = new ServiceCollection();
        services.AddScoped<IGatewayUsageStore>(_ => _store);
        _services = services.BuildServiceProvider();
    }

    public void Dispose() => _services.Dispose();

    private GatewayUsageWriterService Writer() =>
        new(_channel, _services.GetRequiredService<IServiceScopeFactory>(), NullLogger<GatewayUsageWriterService>.Instance);

    private void Record(int output) =>
        _channel.RecordAttempt(_gateway, "m", TokenUsage.None with { OutputTokens = output }, served: true);

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!condition())
            await Task.Delay(10, deadline.Token);
    }

    [Fact]
    public async Task FailingStore_LosesThatUsageOnlyAndKeepsGoing()
    {
        _store.FailNextWrites = 1;
        using var writer = Writer();
        await writer.StartAsync(CancellationToken.None);

        Record(1);
        Record(2);
        await WaitUntilAsync(() => _store.Outputs.Count == 1);

        await writer.StopAsync(CancellationToken.None);
        Assert.Equal([2L], _store.Outputs);
    }

    [Fact]
    public async Task StoppedRightAway_StillWritesWhatWasQueued()
    {
        for (var output = 1; output <= 50; output++)
            Record(output);
        using var writer = Writer();

        await writer.StartAsync(CancellationToken.None);
        await writer.StopAsync(CancellationToken.None);

        Assert.Equal(50, _store.Outputs.Count);
    }

    [Fact]
    public async Task Shutdown_DoesNotCancelTheWriteInProgress()
    {
        _store.Release = new TaskCompletionSource();
        using var writer = Writer();
        await writer.StartAsync(CancellationToken.None);
        Record(7);
        await WaitUntilAsync(() => _store.Started);

        var stopping = writer.StopAsync(CancellationToken.None);
        _store.Release.SetResult();
        await stopping;

        Assert.Equal([7L], _store.Outputs);
    }

    private sealed class FakeUsageStore : IGatewayUsageStore
    {
        private readonly Lock _gate = new();
        private readonly List<long> _outputs = [];
        private volatile bool _started;

        public int FailNextWrites { get; set; }

        public TaskCompletionSource? Release { get; set; }

        public bool Started => _started;

        public IReadOnlyList<long> Outputs
        {
            get
            {
                using var scope = _gate.EnterScope();
                return [.. _outputs];
            }
        }

        public async Task AddAsync(GatewayUsage usage, CancellationToken cancellationToken = default)
        {
            _started = true;
            if (Release is { } release)
                await release.Task.WaitAsync(cancellationToken);
            if (FailNextWrites-- > 0)
                throw new InvalidOperationException("db down");

            using var scope = _gate.EnterScope();
            _outputs.Add(usage.OutputTokens);
        }

        public Task<IReadOnlyList<GatewayUsage>> GetAsync(UsagePeriod period, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
