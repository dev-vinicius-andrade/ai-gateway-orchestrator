using AiGatewayOrchestrator.Application.Configuration;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Application.Services.Sessions;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Infrastructure.Sessions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Infrastructure.Tests.Sessions;

public sealed class RelayEventBackgroundServicesTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeEventStore _store = new();
    private readonly ServiceProvider _services;
    private readonly RelayEventChannel _channel = new(TimeProvider.System, NullLogger<RelayEventChannel>.Instance);
    private readonly RelayCallContext _call = new("session-1", Guid.NewGuid());

    public RelayEventBackgroundServicesTests()
    {
        var services = new ServiceCollection();
        services.AddScoped<IRelayEventStore>(_ => _store);
        _services = services.BuildServiceProvider();
    }

    public void Dispose() => _services.Dispose();

    private RelayEventWriterService Writer() =>
        new(_channel, _services.GetRequiredService<IServiceScopeFactory>(), NullLogger<RelayEventWriterService>.Instance);

    private RelayEventRetentionService Retention(int retentionDays = 30) =>
        new(
            _services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new SessionsOptions { RetentionDays = retentionDays }),
            new FixedClock(Now),
            NullLogger<RelayEventRetentionService>.Instance);

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!condition())
            await Task.Delay(10, deadline.Token);
    }

    [Fact]
    public async Task Writer_StoresRecordedEventsInTheBackground()
    {
        using var writer = Writer();
        await writer.StartAsync(CancellationToken.None);

        _channel.Record(_call, new RelayEventDraft(RelayEventKinds.RequestStarted));
        _channel.Record(_call, new RelayEventDraft(RelayEventKinds.RequestCompleted));
        await WaitUntilAsync(() => _store.Stored.Count == 2);

        await writer.StopAsync(CancellationToken.None);
        Assert.Equal([RelayEventKinds.RequestStarted, RelayEventKinds.RequestCompleted], _store.Stored.Select(relayEvent => relayEvent.Kind));
    }

    [Fact]
    public async Task Writer_FailingStore_DropsTheBatchAndKeepsGoing()
    {
        _store.FailNextWrites = 1;
        using var writer = Writer();
        await writer.StartAsync(CancellationToken.None);

        _channel.Record(_call, new RelayEventDraft(RelayEventKinds.RequestStarted));
        await WaitUntilAsync(() => _store.Attempts == 1);
        _channel.Record(_call, new RelayEventDraft(RelayEventKinds.RequestCompleted));
        await WaitUntilAsync(() => _store.Stored.Count == 1);

        await writer.StopAsync(CancellationToken.None);
        Assert.Equal(RelayEventKinds.RequestCompleted, Assert.Single(_store.Stored).Kind);
    }

    [Fact]
    public async Task Writer_StoppedRightAway_StillWritesWhatWasQueued()
    {
        for (var index = 0; index < 500; index++)
            _channel.Record(_call, new RelayEventDraft(RelayEventKinds.AttemptFailed));
        using var writer = Writer();

        await writer.StartAsync(CancellationToken.None);
        await writer.StopAsync(CancellationToken.None);

        Assert.Equal(500, _store.Stored.Count);
    }

    [Fact]
    public async Task Retention_DeletesEventsOlderThanTheRetention()
    {
        var deleted = await Retention(retentionDays: 7).DeleteExpiredAsync(CancellationToken.None);

        Assert.Equal(3, deleted);
        Assert.Equal(Now.AddDays(-7), _store.LastCutoff);
    }

    [Fact]
    public async Task Retention_FailingStore_IsLoggedAndRetriedNextTime()
    {
        _store.FailNextWrites = 1;

        var deleted = await Retention().DeleteExpiredAsync(CancellationToken.None);

        Assert.Equal(0, deleted);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeEventStore : IRelayEventStore
    {
        private readonly Lock _gate = new();
        private readonly List<RelayEvent> _stored = [];
        private int _attempts;

        public int FailNextWrites { get; set; }

        public int Attempts => Volatile.Read(ref _attempts);

        public DateTimeOffset? LastCutoff { get; private set; }

        public IReadOnlyList<RelayEvent> Stored
        {
            get
            {
                using var scope = _gate.EnterScope();
                return [.. _stored];
            }
        }

        public Task AddRangeAsync(IReadOnlyList<RelayEvent> events, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _attempts);
            ThrowIfFailing();
            using var scope = _gate.EnterScope();
            _stored.AddRange(events);
            return Task.CompletedTask;
        }

        public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken = default)
        {
            ThrowIfFailing();
            LastCutoff = cutoff;
            return Task.FromResult(3);
        }

        public Task<IReadOnlyList<RelaySessionSummary>> GetSessionsAsync(int limit, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<RelayEvent>> GetSessionEventsAsync(string sessionKey, DateTimeOffset? after, int limit, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<RelayEvent>> GetRecentAsync(DateTimeOffset? after, int limit, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        private void ThrowIfFailing()
        {
            if (FailNextWrites <= 0)
                return;

            FailNextWrites--;
            throw new InvalidOperationException("db down");
        }
    }
}
