using Mnemarr.Core.Ideas;

namespace Mnemarr.Core.Test.Ideas;

/// <summary>The card of an idea (ADR 0052): written as a front matter and a body, read back leniently, with what a person added kept.</summary>
public sealed class IdeaCardFixture
{
    private static IdeaCard Card(string title = "Avalanche simulator", string body = "A snow that falls.\n\n## History\n- 2026-11-26: created (idea)") =>
        new(title, "A snowpack in the browser.", "Simulation", IdeaStatus.InProgress, "Validate the terrain.", new DateOnly(2026, 9, 25), new DateOnly(2026, 11, 26), ["https://example.org/lab"], body);

    [Fact]
    public void should_write_the_card_as_a_front_matter_then_the_body_and_read_it_back()
    {
        var text = Card().Render();

        text.Should().StartWith("---\ntitle: Avalanche simulator\npitch: A snowpack in the browser.\ntheme: Simulation\nstatus: in-progress\nnext: Validate the terrain.\ncreated: 2026-09-25\nupdated: 2026-11-26\nlinks: [ \"https://example.org/lab\" ]\n---\nA snow that falls.");
        var back = IdeaCard.Parse(text, "avalanche-simulator");
        back.Should().BeEquivalentTo(Card());
    }

    [Fact]
    public void should_quote_what_yaml_would_read_differently()
    {
        var card = Card("Yes: a \"quoted\" # title") with { Pitch = "true", Next = "12", Theme = "- dash" };

        var back = IdeaCard.Parse(card.Render(), "x");

        back.Title.Should().Be("Yes: a \"quoted\" # title");
        back.Pitch.Should().Be("true");
        back.Next.Should().Be("12");
        back.Theme.Should().Be("- dash");
    }

    [Fact]
    public void should_keep_the_keys_a_person_added_when_the_card_is_written_again()
    {
        var text = "---\ntitle: Idea\nstatus: idea\ntags: [a, b]\nowner: me\n---\nSummary\n";

        var written = IdeaCard.Parse(text, "idea").Render();

        written.Should().Contain("tags:").And.Contain("owner: me");
        IdeaCard.Parse(written, "idea").Other.Keys.Should().BeEquivalentTo("tags", "owner");
    }

    [Theory]
    [InlineData("no front matter at all\n\nJust text", "slug-name", "slug-name", IdeaStatus.Idea)]
    [InlineData("---\ntitle: Kept\nstatus: unknown-word\n---\nbody", "s", "Kept", IdeaStatus.Idea)]
    [InlineData("---\ntitle: [unclosed\n---\nbody", "s", "s", IdeaStatus.Idea)]
    [InlineData("---\ntitle: Never closed\n", "s", "s", IdeaStatus.Idea)]
    public void should_read_what_people_write_by_hand_without_failing(string text, string slug, string title, IdeaStatus status)
    {
        var card = IdeaCard.Parse(text, slug);

        card.Title.Should().Be(title);
        card.Status.Should().Be(status);
    }

    [Fact]
    public void should_keep_a_status_that_is_not_in_the_list_as_it_was_written_until_one_is_chosen()
    {
        var card = IdeaCard.Parse("---\ntitle: Idea\nstatus: blocked\n---\nText", "idea");

        card.Status.Should().Be(IdeaStatus.Idea);
        card.UnknownStatus.Should().Be("blocked");
        card.Render().Should().Contain("status: blocked");
        (card with { UnknownStatus = null, Status = IdeaStatus.Ready }).Render().Should().Contain("status: ready").And.NotContain("blocked");
    }

    [Fact]
    public void should_read_one_address_written_as_text_and_keep_a_value_that_is_not_text_without_writing_a_key_twice()
    {
        var card = IdeaCard.Parse("---\ntitle:\n  - not\n  - text\nlinks: https://example.org/one\n---\nText", "the-slug");

        card.Title.Should().Be("the-slug", "a title that is a list is not a title");
        card.Links.Should().Equal("https://example.org/one");
        var written = card.Render();
        written.Split('\n').Count(line => line.StartsWith("title:", StringComparison.Ordinal)).Should().Be(1, "the card writes its title and the person's list is not written next to it");
        IdeaCard.Parse(written, "the-slug").Title.Should().Be("the-slug");
    }

    [Fact]
    public void should_make_a_field_one_line()
    {
        var card = IdeaCard.Parse("---\ntitle: \"Two\\nlines   here\"\n---\n", "s");

        card.Title.Should().Be("Two lines here");
    }

    [Fact]
    public void should_take_the_summary_before_the_first_heading_and_replace_it_keeping_the_rest()
    {
        var body = "First line.\nSecond.\n\n## Questions\n- one\n\n## History\n- d: x";

        IdeaCard.SummaryOf(body).Should().Be("First line.\nSecond.");
        IdeaCard.WithSummary(body, "New.").Should().Be("New.\n\n## Questions\n- one\n\n## History\n- d: x");
        IdeaCard.WithSummary("## History\n- d", "Added").Should().Be("Added\n\n## History\n- d");
        IdeaCard.WithSummary("only text", string.Empty).Should().BeEmpty();
        IdeaCard.SummaryOf("no heading at all").Should().Be("no heading at all");
    }

    [Fact]
    public void should_add_a_history_line_at_the_end_of_the_history_section_and_make_the_section_when_missing()
    {
        IdeaCard.WithHistory("Text\n\n## History\n- a\n\n## After\nmore", "- b").Should().Be("Text\n\n## History\n- a\n- b\n\n## After\nmore\n");
        IdeaCard.WithHistory("Text", "- a").Should().Be("Text\n\n## History\n- a\n");
        IdeaCard.WithHistory(string.Empty, "- a").Should().Be("## History\n- a\n");
    }

    [Theory]
    [InlineData(IdeaStatus.Done, true)]
    [InlineData(IdeaStatus.Dropped, true)]
    [InlineData(IdeaStatus.Paused, false)]
    [InlineData(IdeaStatus.InProgress, false)]
    public void should_close_only_what_was_built_or_let_go(IdeaStatus status, bool closed)
    {
        IdeaStatuses.IsClosed(status).Should().Be(closed);
        IdeaStatuses.TryParse(IdeaStatuses.NameOf(status), out var parsed).Should().BeTrue();
        parsed.Should().Be(status);
    }

    [Theory]
    [InlineData("Avalanche simulator (WebGL)", "avalanche-simulator-webgl")]
    [InlineData("Revue de maîtrise d'ouvrage", "revue-de-maitrise-d-ouvrage")]
    [InlineData("GPS randonnée simplifié", "gps-randonnee-simplifie")]
    [InlineData("Straße, œuvre, Łódź, año", "strasse-oeuvre-lodz-ano")]
    [InlineData("日本語", "idea")]
    [InlineData("!!!", "idea")]
    public void should_make_a_slug_from_a_title(string title, string slug) => IdeaService.SlugOf(title).Should().Be(slug);

    [Fact]
    public void should_cut_a_long_title_to_a_slug_of_at_most_64_characters()
    {
        var slug = IdeaService.SlugOf(new string('a', 40) + " " + new string('b', 40));

        slug.Length.Should().BeLessThanOrEqualTo(IdeaService.MaxSlug);
        slug.Should().NotEndWith("-");
    }
}
