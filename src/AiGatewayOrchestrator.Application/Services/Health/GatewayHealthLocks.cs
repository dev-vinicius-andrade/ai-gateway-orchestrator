using System.Collections.Concurrent;

namespace AiGatewayOrchestrator.Application.Services.Health;

/// <summary>
/// One async lock per gateway (register as a singleton), so concurrent reports on the same
/// gateway apply one after another and no increment is lost. Reports on different gateways
/// never wait for each other.
/// </summary>
public sealed class GatewayHealthLocks
{
    private readonly ConcurrentDictionary<Guid, SemaphoreSlim> _locks = new();

    /// <summary>Waits for the gateway's lock; dispose the result to release it.</summary>
    public async Task<IDisposable> AcquireAsync(Guid gatewayId, CancellationToken cancellationToken = default)
    {
        var gate = _locks.GetOrAdd(gatewayId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        return new Releaser(gate);
    }

    private sealed class Releaser(SemaphoreSlim gate) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
                gate.Release();
        }
    }
}
