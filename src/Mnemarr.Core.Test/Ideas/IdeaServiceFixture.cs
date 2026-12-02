using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Mnemarr.Core.Accounts;
using Mnemarr.Core.Audit;
using Mnemarr.Core.Git;
using Mnemarr.Core.Ideas;
using Mnemarr.Core.Indexing;
using Mnemarr.Core.Notes;
using Mnemarr.Core.Sources;
using Mnemarr.Core.Test.Git;

namespace Mnemarr.Core.Test.Ideas;

/// <summary>The incubator (ADR 0052) against a real folder: an idea is a folder with its card, every write goes through the note writer, and the life cycle writes its own history.</summary>
public sealed class IdeaServiceFixture : IDisposable
{
    private static readonly NoteActor Alice = new(SourceScope.All, "alice");
    private readonly TestWorkspace _workspace = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.Zero));
    private readonly SqliteSourceStore _store;
    private readonly SqliteAuditLog _audit;
    private readonly IdeaService _ideas;

    public IdeaServiceFixture()
    {
        _store = new SqliteSourceStore(_workspace.Database);
        var index = new SqliteNoteIndex(_workspace.Database);
        _audit = new SqliteAuditLog(_workspace.Database, _clock);
        var paths = _workspace.Paths();
        var options = Options.Create(new GitOptions());
        var policy = new GitPolicy(options, new GitCredentials(options));
        var locks = new SourceLocks();
        var indexer = new SourceIndexer(index, paths, new ScanOutcomes(), _clock, locks);
        var browser = new SqliteNoteBrowser(_workspace.Database);
        var catalog = new SourceCatalog(_store, _audit, paths, _clock, policy);
        var writer = new NoteWriter(catalog, paths, locks, indexer, new SourceSync(new FakeGitEngine(), policy, indexer, paths, locks, new SyncOutcomes(), _clock), browser, _audit);
        _ideas = new IdeaService(catalog, paths, writer, _clock);
    }

    public void Dispose() => _workspace.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private Source Vault(SourceMode mode = SourceMode.ReadWrite)
    {
        var source = new Source(Guid.NewGuid(), "ideas", SourceKind.Ideas, mode, _workspace.Folder("ideas"), _clock.GetUtcNow());
        _store.Add(source);
        return source;
    }

    private static string Card(Source vault, string slug) => File.ReadAllText(Path.Combine(vault.Path, slug, "idea.md"));

    [Fact]
    public async Task should_create_an_idea_as_a_folder_with_a_card_that_tells_how_it_began()
    {
        var vault = Vault();

        var idea = await _ideas.CreateAsync(Alice, new NewIdea("Avalanche simulator", Pitch: "Snow in the browser.", Theme: "Simulation", Summary: "A snowpack that falls."), Token);

        idea.Slug.Should().Be("avalanche-simulator");
        idea.Card.Status.Should().Be(IdeaStatus.Idea);
        idea.Card.Created.Should().Be(new DateOnly(2026, 12, 2));
        Card(vault, "avalanche-simulator").Should().Contain("title: Avalanche simulator").And.Contain("A snowpack that falls.").And.Contain("## History\n- 2026-12-02: created (idea)");
        idea.Files.Should().Equal("avalanche-simulator/idea.md");
        _audit.Recent(5).Should().Contain(entry => entry.Action == "note.created");
    }

    [Fact]
    public async Task should_give_a_second_idea_with_the_same_title_a_slug_of_its_own()
    {
        Vault();

        var first = await _ideas.CreateAsync(Alice, new NewIdea("Same"), Token);
        var second = await _ideas.CreateAsync(Alice, new NewIdea("Same"), Token);

        first.Slug.Should().Be("same");
        second.Slug.Should().Be("same-2");
    }

    [Fact]
    public async Task should_write_the_history_when_the_status_changes_and_keep_the_other_fields()
    {
        var vault = Vault();
        var created = await _ideas.CreateAsync(Alice, new NewIdea("Poker bot", Theme: "Games", Links: ["https://example.org/bot"]), Token);
        _clock.Advance(TimeSpan.FromDays(1));

        var changed = await _ideas.UpdateAsync(Alice, created.Slug, new IdeaChange(Status: IdeaStatus.Exploring, Next: "Read the rules."), created.Version, Token);

        changed.Card.Status.Should().Be(IdeaStatus.Exploring);
        changed.Card.Next.Should().Be("Read the rules.");
        changed.Card.Theme.Should().Be("Games");
        changed.Card.Links.Should().Equal("https://example.org/bot");
        changed.Card.Updated.Should().Be(new DateOnly(2026, 12, 3));
        Card(vault, "poker-bot").Should().Contain("- 2026-12-03: idea → exploring");
    }

    [Fact]
    public async Task should_refuse_a_change_made_on_an_old_version_and_accept_one_without_a_version()
    {
        Vault();
        var created = await _ideas.CreateAsync(Alice, new NewIdea("Idea"), Token);
        await _ideas.UpdateAsync(Alice, created.Slug, new IdeaChange(Pitch: "first"), created.Version, Token);

        var stale = () => _ideas.UpdateAsync(Alice, created.Slug, new IdeaChange(Pitch: "second"), created.Version, Token);
        var jotted = await _ideas.UpdateAsync(Alice, created.Slug, new IdeaChange(Pitch: "third"), null, Token);

        (await stale.Should().ThrowAsync<RejectedException>()).Which.Problem.Should().Be(Problem.Conflict);
        jotted.Card.Pitch.Should().Be("third");
    }

    [Fact]
    public async Task should_replace_the_summary_and_keep_what_follows_it()
    {
        Vault();
        var created = await _ideas.CreateAsync(Alice, new NewIdea("Idea", Summary: "Old"), Token);

        var changed = await _ideas.UpdateAsync(Alice, created.Slug, new IdeaChange(Summary: "New text\n# not a heading cut"), null, Token);

        changed.Card.Summary.Should().Contain("New text").And.Contain("not a heading cut");
        changed.Card.Body.Should().Contain("## History");
    }

    [Fact]
    public async Task should_keep_the_closed_ideas_out_of_the_list_unless_asked_and_filter_by_theme_and_status()
    {
        Vault();
        await _ideas.CreateAsync(Alice, new NewIdea("A", Theme: "Games"), Token);
        var done = await _ideas.CreateAsync(Alice, new NewIdea("B", Theme: "Games", Status: IdeaStatus.Done), Token);
        await _ideas.CreateAsync(Alice, new NewIdea("C", Theme: "Home", Status: IdeaStatus.Paused), Token);

        _ideas.List(SourceScope.All).Select(i => i.Title).Should().BeEquivalentTo("A", "C");
        _ideas.List(SourceScope.All, includeClosed: true).Select(i => i.Title).Should().BeEquivalentTo("A", "B", "C");
        _ideas.List(SourceScope.All, status: IdeaStatus.Done).Select(i => i.Slug).Should().Equal(done.Slug);
        _ideas.List(SourceScope.All, theme: "games").Select(i => i.Title).Should().Equal("A");
        _ideas.Themes(SourceScope.All).Should().Equal("Games", "Home");
    }

    [Fact]
    public async Task should_cut_the_summary_of_the_list_and_leave_out_a_folder_that_holds_no_card()
    {
        var vault = Vault();
        await _ideas.CreateAsync(Alice, new NewIdea("Long", Summary: new string('x', 900)), Token);
        Directory.CreateDirectory(Path.Combine(vault.Path, "not-an-idea"));
        Directory.CreateDirectory(Path.Combine(vault.Path, ".hidden"));

        var list = _ideas.List(SourceScope.All);

        list.Should().ContainSingle().Which.Summary.Length.Should().Be(IdeaCard.SummaryChars);
    }

    [Fact]
    public async Task should_write_replace_list_and_remove_the_files_of_an_idea()
    {
        var vault = Vault();
        var idea = await _ideas.CreateAsync(Alice, new NewIdea("Idea"), Token);

        var path = await _ideas.WriteFileAsync(Alice, idea.Slug, "spec.md", "# Spec\nv1", Token);
        await _ideas.WriteFileAsync(Alice, idea.Slug, "spec.md", "# Spec\nv2", Token);
        await _ideas.WriteFileAsync(Alice, idea.Slug, "questions.md", "?", Token);

        path.Should().Be("idea/spec.md");
        File.ReadAllText(Path.Combine(vault.Path, "idea", "spec.md")).Should().Contain("v2");
        _ideas.Get(SourceScope.All, "idea", mayWrite: true).Files.Should().Equal("idea/idea.md", "idea/questions.md", "idea/spec.md");

        await _ideas.DeleteFileAsync(Alice, idea.Slug, "questions.md", Token);

        _ideas.Get(SourceScope.All, "idea", mayWrite: true).Files.Should().Equal("idea/idea.md", "idea/spec.md");
    }

    [Theory]
    [InlineData("idea.md")]
    [InlineData("IDEA.MD")]
    [InlineData("../escape.md")]
    [InlineData("sub/file.md")]
    [InlineData("notes.txt")]
    [InlineData(".hidden.md")]
    [InlineData("")]
    public async Task should_refuse_a_file_that_is_not_a_plain_markdown_file_of_the_folder_and_never_the_card(string name)
    {
        Vault();
        var idea = await _ideas.CreateAsync(Alice, new NewIdea("Idea"), Token);

        var write = () => _ideas.WriteFileAsync(Alice, idea.Slug, name, "x", Token);

        (await write.Should().ThrowAsync<RejectedException>()).Which.Problem.Should().Be(Problem.Invalid);
    }

    [Theory]
    [InlineData("..")]
    [InlineData("../other")]
    [InlineData("Upper")]
    [InlineData("a/b")]
    [InlineData("")]
    public void should_treat_a_slug_that_is_not_one_as_no_idea_at_all(string slug)
    {
        Vault();

        _ideas.Invoking(i => i.Get(SourceScope.All, slug, mayWrite: true)).Should().Throw<RejectedException>().Which.Problem.Should().Be(Problem.NotFound);
    }

    [Fact]
    public async Task should_remove_an_idea_with_its_files_and_keep_them_in_the_trash_of_a_plain_vault()
    {
        var vault = Vault();
        var idea = await _ideas.CreateAsync(Alice, new NewIdea("Idea"), Token);
        await _ideas.WriteFileAsync(Alice, idea.Slug, "spec.md", "text", Token);

        await _ideas.DeleteAsync(Alice, idea.Slug, Token);

        _ideas.List(SourceScope.All, includeClosed: true).Should().BeEmpty();
        Directory.Exists(Path.Combine(vault.Path, "idea")).Should().BeFalse();
        Directory.EnumerateFiles(Path.Combine(vault.Path, NoteWriter.TrashFolder), "*.md", SearchOption.AllDirectories).Select(Path.GetFileName).Should().BeEquivalentTo("idea.md", "spec.md");
    }

    [Fact]
    public async Task should_refuse_to_write_in_a_vault_that_is_read_only_and_to_read_without_a_vault()
    {
        Vault(SourceMode.ReadOnly);

        var create = () => _ideas.CreateAsync(Alice, new NewIdea("Idea"), Token);

        (await create.Should().ThrowAsync<RejectedException>()).Which.Problem.Should().Be(Problem.Forbidden);
        using var other = new TestWorkspace();
        var none = new IdeaService(new SourceCatalog(new SqliteSourceStore(other.Database), new SqliteAuditLog(other.Database, _clock), other.Paths(), _clock, new GitPolicy(Options.Create(new GitOptions()), new GitCredentials(Options.Create(new GitOptions())))), other.Paths(), null!, _clock);
        none.Invoking(i => i.List(SourceScope.All)).Should().Throw<RejectedException>().Which.Problem.Should().Be(Problem.NotFound);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task should_require_a_title(string title)
    {
        Vault();

        var create = () => _ideas.CreateAsync(Alice, new NewIdea(title), Token);

        (await create.Should().ThrowAsync<RejectedException>()).Which.Problem.Should().Be(Problem.Invalid);
    }

    [Fact]
    public async Task should_refuse_a_link_that_is_not_an_http_address_and_a_field_that_is_too_long()
    {
        Vault();

        var link = () => _ideas.CreateAsync(Alice, new NewIdea("Idea", Links: ["javascript:alert(1)"]), Token);
        var pitch = () => _ideas.CreateAsync(Alice, new NewIdea("Idea", Pitch: new string('p', IdeaCard.MaxPitch + 1)), Token);

        await link.Should().ThrowAsync<RejectedException>();
        await pitch.Should().ThrowAsync<RejectedException>();
    }

    [Fact]
    public async Task should_keep_the_status_a_person_wrote_when_something_else_changes_and_say_where_it_came_from_when_one_is_chosen()
    {
        var vault = Vault();
        Directory.CreateDirectory(Path.Combine(vault.Path, "stuck"));
        File.WriteAllText(Path.Combine(vault.Path, "stuck", "idea.md"), "---\ntitle: Stuck\nstatus: blocked\n---\nText\n");

        await _ideas.UpdateAsync(Alice, "stuck", new IdeaChange(Pitch: "A pitch"), null, Token);
        var untouched = Card(vault, "stuck");
        await _ideas.UpdateAsync(Alice, "stuck", new IdeaChange(Status: IdeaStatus.Exploring), null, Token);

        untouched.Should().Contain("status: blocked").And.NotContain("→");
        Card(vault, "stuck").Should().Contain("status: exploring").And.Contain("blocked → exploring");
    }

    [Fact]
    public async Task should_not_read_an_idea_whose_folder_is_a_link_to_a_folder_elsewhere()
    {
        var vault = Vault();
        var outside = _workspace.Folder("elsewhere-folder");
        File.WriteAllText(Path.Combine(outside, "idea.md"), "---\ntitle: Secret\n---\nnot in the vault");
        File.CreateSymbolicLink(Path.Combine(vault.Path, "linked-folder"), outside);
        await _ideas.CreateAsync(Alice, new NewIdea("Real"), Token);

        _ideas.List(SourceScope.All).Select(i => i.Title).Should().Equal("Real");
        _ideas.Invoking(i => i.Get(SourceScope.All, "linked-folder", mayWrite: true)).Should().Throw<RejectedException>().Which.Problem.Should().Be(Problem.NotFound);
    }

    [Fact]
    public async Task should_not_follow_a_card_that_is_a_link_to_a_file_elsewhere()
    {
        var vault = Vault();
        var outside = Path.Combine(_workspace.Folder("elsewhere"), "secret.md");
        File.WriteAllText(outside, "---\ntitle: Secret\n---\nnot an idea");
        Directory.CreateDirectory(Path.Combine(vault.Path, "linked"));
        File.CreateSymbolicLink(Path.Combine(vault.Path, "linked", "idea.md"), outside);

        _ideas.List(SourceScope.All).Should().BeEmpty();
    }
}
