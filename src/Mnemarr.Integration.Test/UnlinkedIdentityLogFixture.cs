using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Mnemarr.Core.Audit;
using Mnemarr.Host.Security;

namespace Mnemarr.Integration.Test;

/// <summary>A token whose subject no account is linked to is written in the audit once per subject and per ten minutes (ADR 0051): the administrator sees the subject to link, and a client that retries does not fill the log.</summary>
public sealed class UnlinkedIdentityLogFixture
{
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.Zero));
    private readonly RecordingAudit _audit = new();

    private UnlinkedIdentityLog Subject() => new(_audit, _clock, NullLogger<UnlinkedIdentityLog>.Instance);

    [Fact]
    public void should_write_a_subject_once_and_again_only_after_ten_minutes()
    {
        var log = Subject();

        log.Record("subject-1", "the-person");
        log.Record("subject-1", "the-person");
        _clock.Advance(TimeSpan.FromMinutes(9));
        log.Record("subject-1", "the-person");
        _clock.Advance(TimeSpan.FromMinutes(2));
        log.Record("subject-1", "the-person");

        _audit.Lines.Should().HaveCount(2, "one line, then one again when ten minutes have gone by");
        _audit.Lines[0].Should().Contain("mcp.oauth-unlinked").And.Contain("the-person").And.Contain("subject-1");
    }

    [Fact]
    public void should_keep_each_subject_apart_and_write_a_name_that_the_provider_did_not_give_as_a_dash()
    {
        var log = Subject();

        log.Record("subject-1", null);
        log.Record("subject-2", "the-other");

        _audit.Lines.Should().HaveCount(2);
        _audit.Lines[0].Should().Contain("target=-");
    }

    [Fact]
    public void should_write_one_line_when_the_same_subject_retries_at_the_same_moment()
    {
        var log = Subject();

        Parallel.For(0, 32, _ => log.Record("subject-1", "the-person"));

        _audit.Lines.Should().ContainSingle();
    }

    private sealed class RecordingAudit : IAuditLog
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<string> _lines = new();

        public IReadOnlyList<string> Lines => [.. _lines];

        public void Append(string actor, string action, string target, string detail = "") => _lines.Enqueue($"{actor} {action} target={target} {detail}");

        public int Prune(DateTimeOffset before) => 0;

        public IReadOnlyList<AuditEvent> Recent(int limit, string? action = null, long? before = null) => [];
    }
}
