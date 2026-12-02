using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Mnemarr.Host.Security;

namespace Mnemarr.Integration.Test;

/// <summary>An identity provider that cannot be asked is told in the log, once a minute and not at every retry of a client; a token that is merely not valid is not (ADR 0051).</summary>
public sealed class ProviderDownLogFixture
{
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.Zero));
    private readonly CapturingLogger _logger = new();

    private static InvalidOperationException Down() => new("IDX20803: Unable to obtain configuration from: 'https://idp.example/.well-known/openid-configuration'.");

    [Fact]
    public void should_tell_that_the_provider_cannot_be_asked_once_a_minute()
    {
        var log = new ProviderDownLog(_clock, _logger);

        log.Record(Down());
        log.Record(Down());
        _clock.Advance(TimeSpan.FromSeconds(59));
        log.Record(Down());
        _clock.Advance(TimeSpan.FromSeconds(2));
        log.Record(Down());

        _logger.Warnings.Should().HaveCount(2, "one line, then one again when a minute has gone by");
        _logger.Warnings[0].Should().Contain("MNEMARR__MCP__OAUTH__AUTHORITY");
    }

    [Fact]
    public void should_stay_silent_about_a_token_that_is_merely_not_valid()
    {
        var log = new ProviderDownLog(_clock, _logger);

        log.Record(new InvalidOperationException("IDX10223: Lifetime validation failed. The token is expired."));

        _logger.Warnings.Should().BeEmpty();
    }

    private sealed class CapturingLogger : ILogger<ProviderDownLog>
    {
        public List<string> Warnings { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning)
            {
                Warnings.Add(formatter(state, exception));
            }
        }
    }
}
