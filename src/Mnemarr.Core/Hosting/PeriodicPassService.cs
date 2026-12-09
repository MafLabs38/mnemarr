using Microsoft.Extensions.Hosting;

namespace Mnemarr.Core.Hosting;

/// <summary>
/// A background service that makes one pass at start, without holding the start back, and again every period: what the retention of the audit log
/// and of the journal of the agents have in common. The timer is made before the first pass, so that a test with a fake clock can move it once the first pass is signalled.
/// </summary>
public abstract class PeriodicPassService : BackgroundService
{
    private readonly TimeSpan _every;
    private readonly TimeProvider _clock;

    protected PeriodicPassService(TimeSpan every, TimeProvider clock)
    {
        _every = every;
        _clock = clock;
    }

    /// <summary>One pass. It handles its own failures: an exception that leaves it stops the service.</summary>
    protected abstract Task PassAsync(CancellationToken cancellationToken);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Start does not wait for the first pass: a slow or locked store must not hold the host back.
        await Task.Yield();
        using var timer = new PeriodicTimer(_every, _clock);
        do
        {
            await PassAsync(stoppingToken);
        }
        while (await WaitAsync(timer, stoppingToken));
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken cancellationToken)
    {
        try
        {
            return await timer.WaitForNextTickAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
