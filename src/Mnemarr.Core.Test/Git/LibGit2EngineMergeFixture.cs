using LibGit2Sharp;
using Mnemarr.Core.Git;

namespace Mnemarr.Core.Test.Git;

/// <summary>ADR 0054: a checkout and its remote branch that both moved are merged; the files both sides changed are read in three versions and settled in one merge commit. Two clones play the server and the person's computer, on a bare remote.</summary>
public sealed class LibGit2EngineMergeFixture : IDisposable
{
    private static readonly GitAuthor Server = new("mnemarr", "mnemarr@localhost");
    private static readonly GitAuthor Desktop = new("maf", "maf@homelab.example");
    private readonly TestWorkspace _workspace = new();
    private readonly LibGit2Engine _engine = new();
    private readonly string _remote;
    private readonly string _server;
    private readonly string _desktop;

    public LibGit2EngineMergeFixture()
    {
        var seed = new OriginRepository(_workspace.Folder("seed"));
        seed.Commit("README.md", "# Course\nline one\nline two\nline three\n");
        seed.Commit("notes/rsa.md", "# RSA\n");
        _remote = Path.Combine(_workspace.SourcesFolder, "remote.git");
        Repository.Clone(seed.Folder, _remote, new CloneOptions { IsBare = true });
        _server = Clone("server");
        _desktop = Clone("desktop");
    }

    public void Dispose() => _workspace.Dispose();

    private string Clone(string name)
    {
        var folder = Path.Combine(_workspace.SourcesFolder, name);
        _engine.Sync(_remote, null, folder, null, null, CancellationToken.None);
        return folder;
    }

    /// <summary>A commit in a checkout (as the server or the person), pushed or not.</summary>
    private void Change(string folder, string path, string? content, bool push)
    {
        var full = Path.Combine(folder, path);
        if (content is null)
        {
            File.Delete(full);
        }
        else
        {
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, content);
        }

        _engine.Commit(folder, [path], $"change {path}", folder == _server ? Server : Desktop);
        if (push)
        {
            _engine.Push(_remote, null, folder, null, CancellationToken.None);
        }
    }

    private GitSyncResult SyncServer(GitAuthor? mergeAs) => _engine.Sync(_remote, null, _server, null, mergeAs, CancellationToken.None);

    private GitConflicts Conflicts() => _engine.Conflicts(_remote, null, _server, null, CancellationToken.None);

    private GitSyncResult Resolve(string remote, Dictionary<string, string?> files) =>
        _engine.Resolve(_remote, null, _server, null, new GitResolution(remote, files, "Settle", Server), CancellationToken.None);

    private string RemoteTip()
    {
        using var repository = new Repository(_remote);
        return repository.Head.Tip.Sha;
    }

    private string ServerTip()
    {
        using var repository = new Repository(_server);
        return repository.Head.Tip.Sha;
    }

    private string Text(string path) => File.ReadAllText(Path.Combine(_server, path));

    /// <summary>The checkout is as it was: no merge begun, nothing staged, nothing changed.</summary>
    private void AssertUntouched(string tip)
    {
        using var repository = new Repository(_server);
        repository.Head.Tip.Sha.Should().Be(tip);
        repository.Info.CurrentOperation.Should().Be(CurrentOperation.None);
        repository.RetrieveStatus(new StatusOptions()).IsDirty.Should().BeFalse();
    }

    [Fact]
    public void should_merge_what_both_sides_changed_in_different_files_and_push_it_as_a_fast_forward()
    {
        Change(_server, "notes/aes.md", "# AES\n", push: false);
        Change(_desktop, "notes/ecc.md", "# ECC\n", push: true);

        var result = SyncServer(Server);
        _engine.Push(_remote, null, _server, null, CancellationToken.None);

        result.Action.Should().Be(GitSyncAction.Merged);
        Text("notes/aes.md").Should().Be("# AES\n");
        Text("notes/ecc.md").Should().Be("# ECC\n");
        using var repository = new Repository(_server);
        repository.Head.Tip.Parents.Should().HaveCount(2);
        repository.Head.Tip.Author.Name.Should().Be("mnemarr");
        RemoteTip().Should().Be(ServerTip());
    }

    [Fact]
    public void should_merge_two_changes_to_different_lines_of_the_same_note()
    {
        Change(_server, "README.md", "# Course\nline ONE\nline two\nline three\n", push: false);
        Change(_desktop, "README.md", "# Course\nline one\nline two\nline THREE\n", push: true);

        SyncServer(Server).Action.Should().Be(GitSyncAction.Merged);

        Text("README.md").Should().Be("# Course\nline ONE\nline two\nline THREE\n");
    }

    [Fact]
    public void should_keep_refusing_a_divergence_when_it_may_not_merge()
    {
        Change(_server, "notes/aes.md", "# AES\n", push: false);
        Change(_desktop, "notes/ecc.md", "# ECC\n", push: true);
        var tip = ServerTip();

        var failure = Assert.Throws<GitSyncException>(() => SyncServer(null));

        failure.Code.Should().Be(GitFailure.Diverged);
        AssertUntouched(tip);
    }

    [Fact]
    public void should_stop_at_a_file_both_sides_changed_and_leave_the_checkout_as_it_is()
    {
        Change(_server, "README.md", "# Course\nline one\nBY THE SERVER\nline three\n", push: false);
        Change(_desktop, "README.md", "# Course\nline one\nBY THE PERSON\nline three\n", push: true);
        var tip = ServerTip();

        var failure = Assert.Throws<GitSyncException>(() => SyncServer(Server));

        failure.Code.Should().Be(GitFailure.MergeConflict);
        AssertUntouched(tip);
        Text("README.md").Should().Contain("BY THE SERVER").And.NotContain("<<<<<<<");
    }

    [Fact]
    public void should_refuse_to_merge_a_checkout_with_changes_that_are_not_committed()
    {
        Change(_server, "notes/aes.md", "# AES\n", push: false);
        Change(_desktop, "notes/ecc.md", "# ECC\n", push: true);
        File.WriteAllText(Path.Combine(_server, "draft.md"), "not committed");

        var failure = Assert.Throws<GitSyncException>(() => SyncServer(Server));

        failure.Code.Should().Be(GitFailure.LocalChanges);
        File.ReadAllText(Path.Combine(_server, "draft.md")).Should().Be("not committed");
    }

    [Fact]
    public void should_read_the_three_versions_of_the_file_that_stops_the_merge()
    {
        Change(_server, "README.md", "# Course\nline one\nBY THE SERVER\nline three\n", push: false);
        Change(_server, "notes/aes.md", "# AES\n", push: false);
        Change(_desktop, "README.md", "# Course\nline one\nBY THE PERSON\nline three\n", push: true);

        var conflicts = Conflicts();

        conflicts.Remote.Should().Be(RemoteTip());
        var file = conflicts.Files.Should().ContainSingle().Subject;
        file.Path.Should().Be("README.md");
        file.ByHand.Should().BeFalse();
        file.Base.Should().Be("# Course\nline one\nline two\nline three\n");
        file.Ours.Should().Contain("BY THE SERVER");
        file.Theirs.Should().Contain("BY THE PERSON");
    }

    [Fact]
    public void should_have_no_conflict_when_the_two_sides_merge_by_themselves_or_have_not_diverged()
    {
        Conflicts().Files.Should().BeEmpty();

        Change(_server, "notes/aes.md", "# AES\n", push: false);
        Change(_desktop, "notes/ecc.md", "# ECC\n", push: true);

        Conflicts().Files.Should().BeEmpty();
    }

    [Fact]
    public void should_report_a_file_that_one_side_removed_and_the_other_changed_with_the_missing_side_null()
    {
        Change(_server, "notes/rsa.md", "# RSA\nchanged here\n", push: false);
        Change(_desktop, "notes/rsa.md", null, push: true);

        var file = Conflicts().Files.Should().ContainSingle().Subject;

        file.Path.Should().Be("notes/rsa.md");
        file.Ours.Should().Contain("changed here");
        file.Theirs.Should().BeNull();
    }

    [Fact]
    public void should_settle_the_conflict_in_one_merge_commit_with_both_parents_that_keeps_what_merged_by_itself()
    {
        Change(_server, "README.md", "# Course\nline one\nBY THE SERVER\nline three\n", push: false);
        Change(_desktop, "README.md", "# Course\nline one\nBY THE PERSON\nline three\n", push: false);
        Change(_desktop, "notes/ecc.md", "# ECC\n", push: true);
        var conflicts = Conflicts();

        var result = Resolve(conflicts.Remote, new Dictionary<string, string?> { ["README.md"] = "# Course\nline one\nBY BOTH\nline three\n" });
        _engine.Push(_remote, null, _server, null, CancellationToken.None);

        result.Action.Should().Be(GitSyncAction.Merged);
        Text("README.md").Should().Be("# Course\nline one\nBY BOTH\nline three\n");
        Text("notes/ecc.md").Should().Be("# ECC\n");
        using var repository = new Repository(_server);
        repository.Head.Tip.Parents.Should().HaveCount(2);
        repository.Head.Tip.Message.Should().StartWith("Settle");
        repository.Info.CurrentOperation.Should().Be(CurrentOperation.None);
        repository.RetrieveStatus(new StatusOptions()).IsDirty.Should().BeFalse();
        RemoteTip().Should().Be(ServerTip());
        Conflicts().Files.Should().BeEmpty();
    }

    [Fact]
    public void should_settle_a_file_that_was_removed_on_one_side_by_removing_it()
    {
        Change(_server, "notes/rsa.md", "# RSA\nchanged here\n", push: false);
        Change(_desktop, "notes/rsa.md", null, push: true);
        var conflicts = Conflicts();

        Resolve(conflicts.Remote, new Dictionary<string, string?> { ["notes/rsa.md"] = null });

        File.Exists(Path.Combine(_server, "notes/rsa.md")).Should().BeFalse();
        using var repository = new Repository(_server);
        repository.Head.Tip.Parents.Should().HaveCount(2);
        repository.RetrieveStatus(new StatusOptions()).IsDirty.Should().BeFalse();
    }

    [Fact]
    public void should_refuse_to_settle_when_the_remote_moved_since_the_conflicts_were_read()
    {
        Change(_server, "README.md", "# Course\nline one\nBY THE SERVER\nline three\n", push: false);
        Change(_desktop, "README.md", "# Course\nline one\nBY THE PERSON\nline three\n", push: true);
        var conflicts = Conflicts();
        Change(_desktop, "notes/ecc.md", "# ECC\n", push: true);
        var tip = ServerTip();

        var failure = Assert.Throws<GitSyncException>(() => Resolve(conflicts.Remote, new Dictionary<string, string?> { ["README.md"] = "# Course\n" }));

        failure.Code.Should().Be(GitFailure.RemoteMoved);
        AssertUntouched(tip);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("extra")]
    public void should_refuse_to_settle_when_the_files_given_are_not_exactly_the_files_that_stop_the_merge(string mistake)
    {
        Change(_server, "README.md", "# Course\nline one\nBY THE SERVER\nline three\n", push: false);
        Change(_desktop, "README.md", "# Course\nline one\nBY THE PERSON\nline three\n", push: true);
        var conflicts = Conflicts();
        var tip = ServerTip();
        var files = mistake == "missing"
            ? new Dictionary<string, string?> { ["notes/rsa.md"] = "# RSA\n" }
            : new Dictionary<string, string?> { ["README.md"] = "# Course\n", ["notes/rsa.md"] = "# overwritten\n" };

        var failure = Assert.Throws<GitSyncException>(() => Resolve(conflicts.Remote, files));

        failure.Code.Should().Be(GitFailure.MergeConflict);
        AssertUntouched(tip);
        Text("notes/rsa.md").Should().Be("# RSA\n");
    }

    [Fact]
    public void should_refuse_to_settle_when_nothing_has_diverged()
    {
        Change(_desktop, "notes/ecc.md", "# ECC\n", push: true);
        _engine.Sync(_remote, null, _server, null, null, CancellationToken.None);

        var failure = Assert.Throws<GitSyncException>(() => Resolve(RemoteTip(), new Dictionary<string, string?> { ["README.md"] = "# x\n" }));

        failure.Code.Should().Be(GitFailure.NoConflict);
    }

    [Theory]
    [InlineData("img/diagram.png", "a\0b-ours", "a\0b-theirs")]
    [InlineData(".obsidian/app.json", "{\"ours\":1}", "{\"theirs\":1}")]
    [InlineData("notes/readme.txt", "ours", "theirs")]
    [InlineData("notes/binary.md", "a\0b-ours", "a\0b-theirs")]
    public void should_leave_a_conflict_in_what_is_not_a_note_or_not_text_to_a_person_and_show_none_of_it(string path, string ours, string theirs)
    {
        Change(_server, path, "base", push: false);
        Change(_desktop, path, "base", push: false);
        _engine.Push(_remote, null, _desktop, null, CancellationToken.None);
        _engine.Sync(_remote, null, _server, null, Server, CancellationToken.None);
        _engine.Push(_remote, null, _server, null, CancellationToken.None);
        _engine.Sync(_remote, null, _desktop, null, null, CancellationToken.None);
        Change(_server, path, ours, push: false);
        Change(_desktop, path, theirs, push: true);
        var tip = ServerTip();

        var file = Conflicts().Files.Should().ContainSingle().Subject;
        var failure = Assert.Throws<GitSyncException>(() => Resolve(Conflicts().Remote, new Dictionary<string, string?> { [path] = "settled" }));

        file.ByHand.Should().BeTrue();
        (file.Base, file.Ours, file.Theirs).Should().Be((null, null, null));
        failure.Code.Should().Be(GitFailure.MergeConflict);
        AssertUntouched(tip);
    }

    [Fact]
    public void should_read_a_conflict_in_a_note_with_the_other_markdown_extension_as_a_note()
    {
        Change(_server, "notes/old.markdown", "base\n", push: false);
        _engine.Push(_remote, null, _server, null, CancellationToken.None);
        _engine.Sync(_remote, null, _desktop, null, null, CancellationToken.None);
        Change(_server, "notes/old.markdown", "ours\n", push: false);
        Change(_desktop, "notes/old.markdown", "theirs\n", push: true);

        var file = Conflicts().Files.Should().ContainSingle().Subject;

        file.ByHand.Should().BeFalse();
        (file.Ours, file.Theirs).Should().Be(("ours\n", "theirs\n"));
    }

    [Fact]
    public void should_refuse_to_settle_in_a_checkout_with_changes_that_are_not_committed_and_keep_them()
    {
        Change(_server, "README.md", "# Course\nline one\nBY THE SERVER\nline three\n", push: false);
        Change(_desktop, "README.md", "# Course\nline one\nBY THE PERSON\nline three\n", push: true);
        var conflicts = Conflicts();
        File.WriteAllText(Path.Combine(_server, "draft.md"), "not committed");

        var failure = Assert.Throws<GitSyncException>(() => Resolve(conflicts.Remote, new Dictionary<string, string?> { ["README.md"] = "# Course\n" }));

        failure.Code.Should().Be(GitFailure.LocalChanges);
        File.ReadAllText(Path.Combine(_server, "draft.md")).Should().Be("not committed");
        using var repository = new Repository(_server);
        repository.Info.CurrentOperation.Should().Be(CurrentOperation.None);
    }

    [Fact]
    public void should_put_the_checkout_back_when_settling_fails_after_the_merge_has_begun()
    {
        Change(_server, "README.md", "# Course\nline one\nBY THE SERVER\nline three\n", push: false);
        Change(_desktop, "README.md", "# Course\nline one\nBY THE PERSON\nline three\n", push: true);
        var conflicts = Conflicts();
        var tip = ServerTip();

        // A lone surrogate is not text: the merge is already begun in the checkout when it is found, and must be undone.
        var failure = Assert.Throws<GitSyncException>(() => Resolve(conflicts.Remote, new Dictionary<string, string?> { ["README.md"] = "# Course\n\uD800" }));

        failure.Code.Should().Be(GitFailure.MergeConflict);
        AssertUntouched(tip);
        Text("README.md").Should().Contain("BY THE SERVER").And.NotContain("<<<<<<<");
        Resolve(conflicts.Remote, new Dictionary<string, string?> { ["README.md"] = "# Course\nsettled\n" }).Action.Should().Be(GitSyncAction.Merged);
        Text("README.md").Should().Be("# Course\nsettled\n");
    }
}
