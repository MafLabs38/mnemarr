using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Mnemarr.Core.Accounts;
using Mnemarr.Core.Hosting;
using Mnemarr.Core.Notes;
using Mnemarr.Core.Sources;

namespace Mnemarr.Core.Journal;

/// <summary>Forgets the notes of the journal of the agents that were last written more than <see cref="JournalOptions.RetentionDays"/> ago: at start, then every six hours (ADR 0055).</summary>
public sealed partial class JournalRetentionService : PeriodicPassService
{
    private readonly SourceCatalog _catalog;
    private readonly NoteWriter _writer;
    private readonly IOptions<JournalOptions> _options;
    private readonly TimeProvider _clock;
    private readonly ILogger<JournalRetentionService> _logger;

    public JournalRetentionService(SourceCatalog catalog, NoteWriter writer, IOptions<JournalOptions> options, TimeProvider clock, ILogger<JournalRetentionService> logger)
        : base(TimeSpan.FromHours(6), clock)
    {
        _catalog = catalog;
        _writer = writer;
        _options = options;
        _clock = clock;
        _logger = logger;
    }

    protected override Task PassAsync(CancellationToken cancellationToken) => PruneAsync(cancellationToken);

    /// <summary>One pass.</summary>
    internal async Task PruneAsync(CancellationToken cancellationToken)
    {
        var days = _options.Value.RetentionDays;
        if (days == 0)
        {
            return;
        }

        try
        {
            var before = _clock.GetUtcNow().AddDays(-days);
            foreach (var source in _catalog.List(SourceScope.All).Where(source => source.Kind == SourceKind.AgentsJournal))
            {
                var removed = await _writer.ExpireAsync(source, before, cancellationToken);
                if (removed > 0)
                {
                    LogPruned(removed);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogFailed(ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Forgot {Count} notes of the journal of the agents that were past their retention.")]
    private partial void LogPruned(int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The journal of the agents could not be pruned.")]
    private partial void LogFailed(Exception exception);
}
