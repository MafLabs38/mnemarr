using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Mnemarr.Core.Hosting;
using Mnemarr.Core.Storage;

namespace Mnemarr.Core.Audit;

/// <summary>Forgets the events of the audit log older than <see cref="AuditOptions.RetentionDays"/>: at start, then every six hours.</summary>
public sealed partial class AuditRetentionService : PeriodicPassService
{
    private readonly IAuditLog _audit;
    private readonly IOptions<AuditOptions> _options;
    private readonly TimeProvider _clock;
    private readonly ILogger<AuditRetentionService> _logger;

    public AuditRetentionService(IAuditLog audit, IOptions<AuditOptions> options, TimeProvider clock, ILogger<AuditRetentionService> logger)
        : base(TimeSpan.FromHours(6), clock)
    {
        _audit = audit;
        _options = options;
        _clock = clock;
        _logger = logger;
    }

    protected override Task PassAsync(CancellationToken cancellationToken)
    {
        Prune();
        return Task.CompletedTask;
    }

    /// <summary>One pass.</summary>
    internal void Prune()
    {
        try
        {
            var removed = _audit.Prune(_clock.GetUtcNow().AddDays(-_options.Value.RetentionDays));
            if (removed > 0)
            {
                LogPruned(removed);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogFailed(ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Forgot {Count} events of the audit log that were past their retention.")]
    private partial void LogPruned(int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The audit log could not be pruned.")]
    private partial void LogFailed(Exception exception);
}
