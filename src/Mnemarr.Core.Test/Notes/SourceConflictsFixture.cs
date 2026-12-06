using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Mnemarr.Core.Accounts;
using Mnemarr.Core.Audit;
using Mnemarr.Core.Git;
using Mnemarr.Core.Indexing;
using Mnemarr.Core.Notes;
using Mnemarr.Core.Sources;
using Mnemarr.Core.Test.Git;

namespace Mnemarr.Core.Test.Notes;

public sealed class SourceConflictsFixture : IDisposable
{
    private static readonly NoteActor Alice = new(SourceScope.All, "alice");
    private readonly TestWorkspace _workspace = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 6, 9, 0, 0, TimeSpan.Zero));
    private readonly FakeGitEngine _engine = new();
    private readonly SqliteSourceStore _store;
    private readonly SqliteAuditLog _audit;
    private readonly SourceConflicts _subject;

    public SourceConflictsFixture()
    {
        _store = new SqliteSourceStore(_workspace.Database);
        _audit = new SqliteAuditLog(_workspace.Database, _clock);
        var paths = _workspace.Paths();
        var options = Options.Create(new GitOptions { Hosts = ["github.example"] });
        var policy = new GitPolicy(options, new GitCredentials(options));
        var locks = new SourceLocks();
        var indexer = new SourceIndexer(new SqliteNoteIndex(_workspace.Database), paths, new ScanOutcomes(), _clock, locks);
        var catalog = new SourceCatalog(_store, _audit, paths, _clock, policy);
        _subject = new SourceConflicts(catalog, new SourceSync(_engine, policy, indexer, paths, locks, new SyncOutcomes(), _clock), _audit);
    }

    public void Dispose() => _workspace.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private Source Declare(string name = "courses", SourceMode mode = SourceMode.ReadWrite, SourceKind kind = SourceKind.Knowledge, bool git = true)
    {
        var source = new Source(Guid.NewGuid(), name, kind, mode, _workspace.Folder(name), _clock.GetUtcNow(), Repository: git ? new GitRepository("https://github.example/org/notes", "main", null) : null);
        _store.Add(source);
        return source;
    }

    private static ResolvedFile[] One(string text = "# merged") => [new ResolvedFile("a.md", text)];

    [Fact]
    public async Task should_read_the_conflicts_of_a_source_the_caller_may_touch()
    {
        var source = Declare(mode: SourceMode.ReadOnly);
        _engine.ConflictsResult = () => new GitConflicts("remote1", [new GitConflictFile("a.md", "b", "o", "t", ByHand: false)]);

        var conflicts = await _subject.ReadAsync(SourceScope.All, source.Id, Token);

        conflicts.Files.Should().ContainSingle();
    }

    [Fact]
    public async Task should_settle_the_conflicts_and_audit_who_did_it_without_the_text()
    {
        var source = Declare();

        var report = await _subject.ResolveAsync(Alice, source.Id, "remote1", [new ResolvedFile("a.md", "# secret text"), new ResolvedFile("b/c.md", null, Remove: true)], Token);

        report.Git.Pushed.Should().BeTrue();
        var events = _audit.Recent(10, "source.conflicts-settled");
        var settled = events.Should().ContainSingle().Subject;
        settled.Actor.Should().Be("alice");
        settled.Target.Should().Be("courses");
        settled.Detail.Should().Be("a.md, b/c.md").And.NotContain("secret");
    }

    [Fact]
    public async Task should_not_settle_in_a_source_that_is_not_open_for_writing()
    {
        var source = Declare(mode: SourceMode.ReadOnly);

        var refusal = await Assert.ThrowsAsync<RejectedException>(() => _subject.ResolveAsync(Alice, source.Id, "remote1", One(), Token));

        refusal.Problem.Should().Be(Problem.Forbidden);
        _engine.Resolved.Should().BeEmpty();
    }

    [Fact]
    public async Task should_accept_a_text_just_under_the_limit_measured_in_bytes()
    {
        var source = Declare();

        var report = await _subject.ResolveAsync(Alice, source.Id, "remote1", One(new string('é', 1_000_000)), Token);

        report.Git.Pushed.Should().BeTrue();
    }

    [Fact]
    public async Task should_refuse_a_source_that_is_a_folder()
    {
        var source = Declare(git: false);

        var refusal = await Assert.ThrowsAsync<RejectedException>(() => _subject.ReadAsync(SourceScope.All, source.Id, Token));

        refusal.Problem.Should().Be(Problem.Invalid);
    }

    [Fact]
    public async Task should_treat_a_source_out_of_the_scope_as_absent()
    {
        var source = Declare();

        var refusal = await Assert.ThrowsAsync<RejectedException>(() => _subject.ReadAsync(new SourceScope([Guid.NewGuid()]), source.Id, Token));

        refusal.Problem.Should().Be(Problem.NotFound);
    }

    public static TheoryData<string, ResolvedFile[]> Mistakes => new()
    {
        { " ", [new ResolvedFile("a.md", "x")] },
        { "remote1", [] },
        { "remote1", [new ResolvedFile("a.md", null)] },
        { "remote1", [new ResolvedFile("a.md", "x", Remove: true)] },
        { "remote1", [new ResolvedFile("a.md", "x"), new ResolvedFile("a.md", "y")] },
        { "remote1", [new ResolvedFile("a.md", "no\0nul")] },
        { "remote1", [new ResolvedFile("a.md", "lone \uD800 surrogate")] },
        { "remote1", [new ResolvedFile("a.md", new string('é', 1_100_000))] },
    };

    [Theory]
    [MemberData(nameof(Mistakes))]
    public async Task should_refuse_a_resolution_that_is_not_well_formed_before_touching_anything(string remote, ResolvedFile[] files)
    {
        var source = Declare();

        var refusal = await Assert.ThrowsAsync<RejectedException>(() => _subject.ResolveAsync(Alice, source.Id, remote, files, Token));

        refusal.Problem.Should().Be(Problem.Invalid);
        _engine.Resolved.Should().BeEmpty();
        _audit.Recent(10, "source.conflicts-settled").Should().BeEmpty();
    }
}
