using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Mnemarr.Core.Accounts;
using Mnemarr.Core.Git;
using Mnemarr.Core.Indexing;
using Mnemarr.Core.Sources;

namespace Mnemarr.Core.Test.Git;

public sealed class SourceSyncFixture : IDisposable
{
    private readonly TestWorkspace _workspace = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 4, 9, 0, 0, TimeSpan.Zero));
    private readonly FakeGitEngine _engine = new();
    private readonly SyncOutcomes _outcomes = new();
    private readonly SourceLocks _locks = new();
    private readonly SqliteNoteIndex _index;
    private readonly SourceSync _subject;
    private readonly GitOptions _options = new() { Hosts = ["github.example"], Credentials = { ["github"] = new GitCredentialOptions { Host = "github.example", Token = "secret-token" } } };

    public SourceSyncFixture()
    {
        _index = new SqliteNoteIndex(_workspace.Database);
        var paths = _workspace.Paths();
        var indexer = new SourceIndexer(_index, paths, new ScanOutcomes(), _clock, _locks);
        var wrapped = Options.Create(_options);
        _subject = new SourceSync(_engine, new GitPolicy(wrapped, new GitCredentials(wrapped)), indexer, paths, _locks, _outcomes, _clock);
    }

    public void Dispose() => _workspace.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private Source Git(string folder, string url = "https://github.example/org/notes", string? branch = "main", string? credential = "github", string name = "notes", SourceMode mode = SourceMode.ReadOnly)
    {
        var source = new Source(Guid.NewGuid(), name, SourceKind.Knowledge, mode, folder, _clock.GetUtcNow(), Repository: new GitRepository(url, branch, credential));
        new SqliteSourceStore(_workspace.Database).Add(source);
        return source;
    }

    [Fact]
    public async Task should_sync_with_the_secret_of_the_credential_for_its_host_and_read_what_came_in()
    {
        var folder = _workspace.Folder("notes");
        TestWorkspace.Write(folder, "a.md", "# Alpha\nWords about docker.\n");
        var source = Git(folder);
        _engine.Result = () => new GitSyncResult(GitSyncAction.Updated, "def456");

        var report = await _subject.SyncAsync(source, waitForTurn: false, Token);

        report.Action.Should().Be(GitSyncAction.Updated);
        report.Head.Should().Be("def456");
        report.Index.Should().Be(new IndexReport(Added: 1, Updated: 0, Removed: 0, Unchanged: 0));
        _engine.Calls.Should().ContainSingle().Which.Should().Be(("https://github.example/org/notes", "main", folder, new GitSecret("x-access-token", "secret-token")));
        _outcomes.Of(source.Id).Should().Be(new SyncOutcome(_clock.GetUtcNow(), null, "def456"));
    }

    [Fact]
    public async Task should_push_what_is_waiting_after_a_sync_of_a_source_that_is_open_for_writing_and_never_for_one_that_is_not()
    {
        var writable = Git(_workspace.Folder("rw"), name: "rw", mode: SourceMode.ReadWrite);
        var readOnly = Git(_workspace.Folder("ro"), name: "ro");

        await _subject.SyncAsync(readOnly, waitForTurn: false, Token);
        _engine.Pushes.Should().Be(0);
        await _subject.SyncAsync(writable, waitForTurn: false, Token);

        _engine.Pushes.Should().Be(1);
    }

    [Fact]
    public async Task should_say_a_push_that_the_host_refused_as_a_failed_sync_with_its_own_code()
    {
        var source = Git(_workspace.Folder("rw"), name: "rw", mode: SourceMode.ReadWrite);
        _engine.OnPush = () => throw new GitSyncException(GitFailure.PushRejected, "refused");

        var refusal = await Assert.ThrowsAsync<RejectedException>(() => _subject.SyncAsync(source, waitForTurn: false, Token));

        refusal.Message.Should().Be(SourceSync.MessageOf(GitFailure.PushRejected));
        _outcomes.Of(source.Id)!.Error.Should().Be(GitFailure.PushRejected);
    }

    [Fact]
    public async Task should_not_read_the_notes_again_when_nothing_was_new()
    {
        var folder = _workspace.Folder("notes");
        TestWorkspace.Write(folder, "a.md", "# Alpha\n");
        var source = Git(folder);

        var report = await _subject.SyncAsync(source, waitForTurn: false, Token);

        report.Action.Should().Be(GitSyncAction.UpToDate);
        report.Index.Should().BeNull();
        _index.Counts(source.Id).Notes.Should().Be(0);
    }

    [Fact]
    public async Task should_sync_a_public_repository_without_a_secret()
    {
        var source = Git(_workspace.Folder("notes"), credential: null);

        await _subject.SyncAsync(source, waitForTurn: false, Token);

        _engine.Calls.Single().Secret.Should().BeNull();
    }

    [Fact]
    public async Task should_refuse_a_source_that_is_a_folder()
    {
        var plain = new Source(Guid.NewGuid(), "plain", SourceKind.Knowledge, SourceMode.ReadOnly, _workspace.Folder("plain"), _clock.GetUtcNow());

        var refusal = await Assert.ThrowsAsync<RejectedException>(() => _subject.SyncAsync(plain, waitForTurn: false, Token));

        refusal.Problem.Should().Be(Problem.Invalid);
        _engine.Calls.Should().BeEmpty();
    }

    [Theory]
    [InlineData(GitFailure.AuthFailed)]
    [InlineData(GitFailure.Unreachable)]
    [InlineData(GitFailure.Diverged)]
    [InlineData(GitFailure.MergeConflict)]
    [InlineData(GitFailure.LocalChanges)]
    [InlineData(GitFailure.BranchNotFound)]
    [InlineData(GitFailure.RepositoryNotFound)]
    [InlineData(GitFailure.FolderNotEmpty)]
    [InlineData(GitFailure.DifferentRepository)]
    [InlineData(GitFailure.Failed)]
    public async Task should_record_the_code_of_a_failure_and_answer_a_conflict_in_fixed_words(string code)
    {
        var source = Git(_workspace.Folder("notes"));
        _engine.Result = () => throw new GitSyncException(code, "detail from the engine that must not be shown: /srv/secret/path https://github.example/org/notes");

        var refusal = await Assert.ThrowsAsync<RejectedException>(() => _subject.SyncAsync(source, waitForTurn: false, Token));

        refusal.Problem.Should().Be(Problem.Conflict);
        refusal.Message.Should().Be(SourceSync.MessageOf(code)).And.NotContain("/srv").And.NotContain("github.example");
        _outcomes.Of(source.Id).Should().Be(new SyncOutcome(_clock.GetUtcNow(), code, null));
    }

    [Fact]
    public async Task should_keep_the_last_commit_when_a_later_sync_fails()
    {
        var source = Git(_workspace.Folder("notes"));
        _engine.Result = () => new GitSyncResult(GitSyncAction.UpToDate, "abc123");
        await _subject.SyncAsync(source, waitForTurn: false, Token);
        _engine.Result = () => throw new GitSyncException(GitFailure.Unreachable, "down");

        await Assert.ThrowsAsync<RejectedException>(() => _subject.SyncAsync(source, waitForTurn: false, Token));

        _outcomes.Of(source.Id)!.Head.Should().Be("abc123");
        _outcomes.Of(source.Id)!.Failed.Should().BeTrue();
    }

    [Fact]
    public async Task should_record_a_disk_that_refuses_as_a_failure_without_its_path()
    {
        var source = Git(_workspace.Folder("notes"));
        _engine.Result = () => throw new UnauthorizedAccessException("/srv/secret/path is read-only");

        var refusal = await Assert.ThrowsAsync<RejectedException>(() => _subject.SyncAsync(source, waitForTurn: false, Token));

        refusal.Message.Should().NotContain("/srv");
        _outcomes.Of(source.Id)!.Error.Should().Be(GitFailure.Failed);
    }

    [Fact]
    public async Task should_not_send_a_credential_to_a_host_that_is_not_its_own_even_if_a_row_says_so()
    {
        _options.Hosts = ["github.example", "elsewhere.example"];
        var source = Git(_workspace.Folder("notes"), url: "https://elsewhere.example/org/notes");

        await Assert.ThrowsAsync<RejectedException>(() => _subject.SyncAsync(source, waitForTurn: false, Token));

        _engine.Calls.Should().BeEmpty("the secret of a credential is for the host it is bound to, whatever the row says");
        _outcomes.Of(source.Id)!.Error.Should().Be(GitFailure.CredentialMissing);
    }

    [Fact]
    public async Task should_say_credential_missing_when_the_credential_was_removed_from_the_settings()
    {
        var source = Git(_workspace.Folder("notes"));
        _options.Credentials.Clear();

        await Assert.ThrowsAsync<RejectedException>(() => _subject.SyncAsync(source, waitForTurn: false, Token));

        _outcomes.Of(source.Id)!.Error.Should().Be(GitFailure.CredentialMissing);
    }

    [Fact]
    public async Task should_refuse_a_folder_that_is_outside_the_roots_now_and_an_address_that_is_not_https()
    {
        var outside = Git(Path.Combine(Path.GetTempPath(), "outside-of-the-roots"));
        var plain = Git(_workspace.Folder("notes"), url: "http://github.example/org/notes", name: "plain");

        await Assert.ThrowsAsync<RejectedException>(() => _subject.SyncAsync(outside, waitForTurn: false, Token));
        await Assert.ThrowsAsync<RejectedException>(() => _subject.SyncAsync(plain, waitForTurn: false, Token));

        _engine.Calls.Should().BeEmpty();
        _outcomes.Of(outside.Id)!.Error.Should().Be(GitFailure.OutsideRoots);
        _outcomes.Of(plain.Id)!.Error.Should().Be(GitFailure.HostNotAllowed);
    }

    [Fact]
    public async Task should_answer_busy_while_a_sync_or_a_pass_of_the_same_source_runs_and_work_again_after()
    {
        var source = Git(_workspace.Folder("notes"));
        using var held = new SemaphoreSlim(0);
        using var release = new SemaphoreSlim(0);
        _engine.During = () =>
        {
            held.Release();
            release.Wait(TimeSpan.FromSeconds(10));
        };
        var first = _subject.SyncAsync(source, waitForTurn: false, Token);
        (await held.WaitAsync(TimeSpan.FromSeconds(10), Token)).Should().BeTrue();

        var refusal = await Assert.ThrowsAsync<RejectedException>(() => _subject.SyncAsync(source, waitForTurn: false, Token));
        release.Release();
        await first;
        _engine.During = null;
        var again = await _subject.SyncAsync(source, waitForTurn: false, Token);

        refusal.Problem.Should().Be(Problem.Busy);
        again.Action.Should().Be(GitSyncAction.UpToDate);
    }

    [Fact]
    public async Task should_hold_the_lock_of_the_source_while_the_checkout_changes_so_that_a_pass_cannot_read_it()
    {
        var source = Git(_workspace.Folder("notes"));
        var lockedDuring = false;
        _engine.During = () => lockedDuring = _locks.Of(source.Id).CurrentCount == 0;

        await _subject.SyncAsync(source, waitForTurn: false, Token);

        lockedDuring.Should().BeTrue();
        _locks.Of(source.Id).CurrentCount.Should().Be(1);
    }

    [Fact]
    public async Task should_release_the_lock_when_the_sync_fails()
    {
        var source = Git(_workspace.Folder("notes"));
        _engine.Result = () => throw new GitSyncException(GitFailure.Unreachable, "down");

        await Assert.ThrowsAsync<RejectedException>(() => _subject.SyncAsync(source, waitForTurn: false, Token));

        _locks.Of(source.Id).CurrentCount.Should().Be(1);
    }

    [Fact]
    public async Task should_stop_a_host_the_operator_narrowed_away_at_the_next_sync_without_calling_the_engine()
    {
        var source = Git(_workspace.Folder("notes"));
        _options.Hosts = ["another.example"];

        var refusal = await Assert.ThrowsAsync<RejectedException>(() => _subject.SyncAsync(source, waitForTurn: false, Token));

        refusal.Message.Should().Be(SourceSync.MessageOf(GitFailure.HostNotAllowed));
        _engine.Calls.Should().BeEmpty();
        _outcomes.Of(source.Id)!.Error.Should().Be(GitFailure.HostNotAllowed);
    }

    [Fact]
    public async Task should_give_up_a_sync_that_takes_longer_than_the_timeout_and_free_the_source()
    {
        var source = Git(_workspace.Folder("notes"));
        _options.SyncTimeoutSeconds = 1;
        _engine.Hang = true;

        var refusal = await Assert.ThrowsAsync<RejectedException>(() => _subject.SyncAsync(source, waitForTurn: false, Token));

        refusal.Message.Should().Be(SourceSync.MessageOf(GitFailure.Unreachable));
        _outcomes.Of(source.Id)!.Error.Should().Be(GitFailure.Unreachable);
        _locks.Of(source.Id).CurrentCount.Should().Be(1);
    }

    [Fact]
    public async Task should_not_record_a_failure_when_the_caller_stops_the_sync()
    {
        var source = Git(_workspace.Folder("notes"));
        using var stop = new CancellationTokenSource();
        _engine.During = stop.Cancel;
        _engine.Hang = true;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _subject.SyncAsync(source, waitForTurn: false, stop.Token));

        _outcomes.Of(source.Id).Should().BeNull();
    }

    [Fact]
    public async Task should_record_an_error_without_a_code_as_a_plain_failure_and_show_none_of_its_message()
    {
        var source = Git(_workspace.Folder("notes"));
        _engine.Result = () => throw new InvalidOperationException("boom at /srv/secret/path with secret-token");

        var refusal = await Assert.ThrowsAsync<RejectedException>(() => _subject.SyncAsync(source, waitForTurn: false, Token));

        refusal.Message.Should().Be(SourceSync.MessageOf(GitFailure.Failed)).And.NotContain("/srv").And.NotContain("secret-token");
        _outcomes.Of(source.Id)!.Error.Should().Be(GitFailure.Failed);
    }

    [Fact]
    public async Task should_wait_for_a_pass_that_is_running_when_asked_to_and_go_on_once_it_ends()
    {
        var source = Git(_workspace.Folder("notes"));
        var gate = _locks.Of(source.Id);
        await gate.WaitAsync(Token);

        var waiting = _subject.SyncAsync(source, waitForTurn: true, Token);
        await Task.Delay(100, Token);
        var finishedEarly = waiting.IsCompleted;
        gate.Release();
        var report = await waiting;

        finishedEarly.Should().BeFalse();
        report.Action.Should().Be(GitSyncAction.UpToDate);
    }

    [Fact]
    public void should_have_words_for_every_code_and_a_default()
    {
        var unknown = SourceSync.MessageOf("an-unknown-code");
        var codes = typeof(GitFailure).GetFields().Where(field => field.IsLiteral).Select(field => (string)field.GetRawConstantValue()!).ToList();

        unknown.Should().Be("The repository could not be synchronised.");
        codes.Should().NotBeEmpty();
        foreach (var code in codes.Where(code => code != GitFailure.Failed))
        {
            SourceSync.MessageOf(code).Should().NotBe(unknown, code);
        }
    }

    [Fact]
    public async Task should_keep_and_read_what_was_pulled_when_the_push_that_follows_is_refused()
    {
        var folder = _workspace.Folder("rw");
        TestWorkspace.Write(folder, "a.md", "# Alpha\npulledword\n");
        var source = Git(folder, name: "rw", mode: SourceMode.ReadWrite);
        _engine.Result = () => new GitSyncResult(GitSyncAction.Updated, "def456");
        _engine.OnPush = () => throw new GitSyncException(GitFailure.PushRejected, "refused");

        var refusal = await Assert.ThrowsAsync<RejectedException>(() => _subject.SyncAsync(source, waitForTurn: false, Token));

        refusal.Message.Should().Be(SourceSync.MessageOf(GitFailure.PushRejected));
        _outcomes.Of(source.Id)!.Error.Should().Be(GitFailure.PushRejected);
        _index.Search(new SearchRequest("pulledword"), SourceScope.All).Should().ContainSingle("the pull is not undone by a push that was refused");
    }

    [Fact]
    public async Task should_let_a_sync_merge_only_in_a_source_that_is_open_for_writing()
    {
        var writable = Git(_workspace.Folder("rw"), name: "rw", mode: SourceMode.ReadWrite);
        var readOnly = Git(_workspace.Folder("ro"), name: "ro");

        await _subject.SyncAsync(readOnly, waitForTurn: false, Token);
        await _subject.SyncAsync(writable, waitForTurn: false, Token);

        _engine.MergedAs.Should().Equal(null, new GitAuthor("mnemarr", "mnemarr@localhost"));
    }

    [Fact]
    public async Task should_read_the_conflicts_without_calling_a_failure_of_the_source_what_a_conflict_is()
    {
        var source = Git(_workspace.Folder("rw"), name: "rw", mode: SourceMode.ReadWrite);
        _engine.ConflictsResult = () => new GitConflicts("remote9", [new GitConflictFile("a.md", "base", "ours", "theirs", Binary: false)]);

        var conflicts = await _subject.ConflictsAsync(source, Token);

        conflicts.Remote.Should().Be("remote9");
        conflicts.Files.Should().ContainSingle().Which.Path.Should().Be("a.md");
        _outcomes.Of(source.Id).Should().BeNull();
    }

    [Fact]
    public async Task should_settle_the_conflicts_push_the_merge_and_read_what_it_brought()
    {
        var folder = _workspace.Folder("rw");
        TestWorkspace.Write(folder, "a.md", "# Alpha\n");
        var source = Git(folder, name: "rw", mode: SourceMode.ReadWrite);
        var files = new Dictionary<string, string?> { ["a.md"] = "# Alpha\nboth\n" };

        var report = await _subject.ResolveAsync(source, "remote9", files, "alice", Token);

        var resolved = _engine.Resolved.Should().ContainSingle().Subject;
        resolved.ExpectedRemote.Should().Be("remote9");
        resolved.Files.Should().BeEquivalentTo(files);
        resolved.Author.Should().Be(new GitAuthor("alice", "mnemarr@localhost"));
        _engine.Pushes.Should().Be(1);
        report.Git.Should().Be(new GitPublish(true, null));
        report.Head.Should().Be("merged1");
        report.Index.Should().NotBeNull();
        _outcomes.Of(source.Id).Should().Be(new SyncOutcome(_clock.GetUtcNow(), null, "merged1"));
    }

    [Fact]
    public async Task should_keep_a_merge_whose_push_was_refused_and_say_why()
    {
        var source = Git(_workspace.Folder("rw"), name: "rw", mode: SourceMode.ReadWrite);
        _engine.OnPush = () => throw new GitSyncException(GitFailure.PushRejected, "refused");

        var report = await _subject.ResolveAsync(source, "remote9", new Dictionary<string, string?> { ["a.md"] = "x" }, "alice", Token);

        report.Git.Should().Be(new GitPublish(false, GitFailure.PushRejected));
        _outcomes.Of(source.Id)!.Error.Should().Be(GitFailure.PushRejected);
    }

    [Theory]
    [InlineData(GitFailure.RemoteMoved)]
    [InlineData(GitFailure.MergeConflict)]
    [InlineData(GitFailure.NoConflict)]
    public async Task should_refuse_a_resolution_in_fixed_words_without_blaming_the_source(string code)
    {
        var source = Git(_workspace.Folder("rw"), name: "rw", mode: SourceMode.ReadWrite);
        _engine.ResolveResult = (_, _) => throw new GitSyncException(code, "detail: /srv/secret");

        var refusal = await Assert.ThrowsAsync<RejectedException>(() => _subject.ResolveAsync(source, "remote9", new Dictionary<string, string?> { ["a.md"] = "x" }, "alice", Token));

        refusal.Problem.Should().Be(Problem.Conflict);
        refusal.Message.Should().Be(SourceSync.MessageOf(code)).And.NotContain("/srv");
        _outcomes.Of(source.Id).Should().BeNull();
        _engine.Pushes.Should().Be(0);
    }
}
