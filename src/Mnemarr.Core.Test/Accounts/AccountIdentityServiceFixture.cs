using Microsoft.Extensions.Options;
using Mnemarr.Core.Accounts;
using Mnemarr.Core.Audit;
using Mnemarr.Core.Configuration;

namespace Mnemarr.Core.Test.Accounts;

/// <summary>The link between a person's account and who they are at the identity provider of the MCP endpoint (ADR 0051): what can be linked, what a token resolves to, and what is audited.</summary>
public sealed class AccountIdentityServiceFixture : IDisposable
{
    private const string Issuer = "https://idp.example/realms/home";
    private readonly AccountsHarness _h = new();
    private readonly McpOAuthOptions _oauth = new() { Authority = Issuer + "/", Resource = "https://mnemarr.example/mcp" };

    public void Dispose() => _h.Dispose();

    private AccountIdentityService Subject(bool oauthOn = true) =>
        new(_h.Accounts, new SqliteAccountIdentityStore(_h.Workspace.Database), _h.Audit, new Monitor(oauthOn ? _oauth : new McpOAuthOptions()), _h.Clock);

    [Fact]
    public void should_link_a_person_to_a_subject_at_the_configured_issuer_and_audit_it()
    {
        var alice = _h.Reader();
        var subject = Subject();

        var identity = subject.Link(alice.Id, "  subject-1  ", "root");

        identity.Should().Be(new AccountIdentity(Issuer, "subject-1", _h.Clock.GetUtcNow()));
        subject.Get(alice.Id).Should().Be(identity);
        _h.Audit.Recent(1).Single().Should().Match<AuditEvent>(e => e.Actor == "root" && e.Action == "account.identity-linked" && e.Target == "alice" && e.Detail == "subject-1");
    }

    [Fact]
    public void should_replace_the_link_of_an_account_and_refuse_a_subject_that_another_account_holds()
    {
        var alice = _h.Reader();
        var bob = _h.Reader("bob");
        var subject = Subject();
        subject.Link(alice.Id, "one", "root");

        subject.Link(alice.Id, "two", "root");
        var taken = () => subject.Link(bob.Id, "two", "root");

        subject.Get(alice.Id)!.Subject.Should().Be("two");
        taken.Should().Throw<RejectedException>().Which.Problem.Should().Be(Problem.Conflict);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("two words")]
    [InlineData("tab\tinside")]
    public void should_refuse_a_subject_that_is_not_one_word(string text)
    {
        var alice = _h.Reader();

        var link = () => Subject().Link(alice.Id, text, "root");

        link.Should().Throw<RejectedException>().Which.Problem.Should().Be(Problem.Invalid);
    }

    [Fact]
    public void should_refuse_a_subject_that_is_too_long()
    {
        var alice = _h.Reader();

        var link = () => Subject().Link(alice.Id, new string('a', AccountIdentityService.MaxSubjectLength + 1), "root");

        link.Should().Throw<RejectedException>().Which.Problem.Should().Be(Problem.Invalid);
    }

    [Fact]
    public void should_link_only_the_account_of_a_person_never_a_service_nor_an_account_of_mnemarr()
    {
        var robot = _h.Robot();
        var system = _h.Service.CreateSystem("consolidation", Roles.Consolidator, "mnemarr");

        var forService = () => Subject().Link(robot.Id, "s", "root");
        var forSystem = () => Subject().Link(system.Id, "s", "root");

        forService.Should().Throw<RejectedException>().Which.Problem.Should().Be(Problem.Invalid);
        forSystem.Should().Throw<RejectedException>().Which.Problem.Should().Be(Problem.NotFound, "an account of Mnemarr itself is absent for people");
    }

    [Fact]
    public void should_say_that_oauth_is_off_when_there_is_no_issuer_to_link_to()
    {
        var alice = _h.Reader();

        var link = () => Subject(oauthOn: false).Link(alice.Id, "s", "root");

        link.Should().Throw<RejectedException>().Which.Message.Should().Contain("OAuth is off");
    }

    [Fact]
    public void should_resolve_a_subject_to_the_account_with_its_role_as_it_is_now_and_every_source()
    {
        var alice = _h.Reader();
        var subject = Subject();
        subject.Link(alice.Id, "subject-1", "root");

        var principal = subject.Resolve(Issuer, "subject-1")!;
        _h.Service.ChangeRole(alice.Id, Roles.Operator, "root");
        var promoted = subject.Resolve(Issuer, "subject-1")!;

        principal.Account.Id.Should().Be(alice.Id);
        principal.Sources.Should().BeNull("a person reaches every source their role allows, as in the interface");
        principal.KeyId.Should().BeNull();
        promoted.Permissions.Should().Contain(Permissions.SourcesManage, "the role is read at every call");
    }

    [Fact]
    public void should_resolve_nobody_for_a_subject_that_is_unknown_an_issuer_that_is_another_or_an_account_that_is_disabled()
    {
        var alice = _h.Reader();
        var subject = Subject();
        subject.Link(alice.Id, "subject-1", "root");

        subject.Resolve(Issuer, "someone-else").Should().BeNull();
        subject.Resolve("https://other.example/realms/home", "subject-1").Should().BeNull();
        _h.Service.SetEnabled(alice.Id, false, "root");
        subject.Resolve(Issuer, "subject-1").Should().BeNull("a disabled account opens nothing");
        _h.Service.SetEnabled(alice.Id, true, "root");
        subject.Resolve(Issuer, "subject-1").Should().NotBeNull("and opens it again when enabled");
    }

    [Fact]
    public void should_unlink_audit_it_and_say_nothing_when_there_was_nothing_to_unlink()
    {
        var alice = _h.Reader();
        var subject = Subject();
        subject.Link(alice.Id, "subject-1", "root");

        subject.Unlink(alice.Id, "root");
        subject.Unlink(alice.Id, "root");

        subject.Get(alice.Id).Should().BeNull();
        subject.Resolve(Issuer, "subject-1").Should().BeNull();
        _h.Audit.Recent(10).Where(e => e.Action == "account.identity-unlinked").Should().ContainSingle();
    }

    [Fact]
    public void should_drop_the_link_with_the_account()
    {
        var alice = _h.Reader();
        var subject = Subject();
        subject.Link(alice.Id, "subject-1", "root");

        _h.Service.Delete(alice.Id, "root");

        subject.Resolve(Issuer, "subject-1").Should().BeNull();
        subject.All().Should().BeEmpty();
    }

    [Fact]
    public void should_tell_a_link_made_at_another_issuer_from_one_at_the_issuer_configured_now()
    {
        var alice = _h.Reader();
        var subject = Subject();
        var identity = subject.Link(alice.Id, "subject-1", "root");

        subject.IsCurrent(identity).Should().BeTrue();
        subject.IsCurrent(identity with { Issuer = "https://old.example/realms/home" }).Should().BeFalse("the page says to link again");
        Subject(oauthOn: false).IsCurrent(identity).Should().BeTrue("with OAuth off there is no provider to compare with, and the links wait");
    }

    private sealed class Monitor(McpOAuthOptions value) : IOptionsMonitor<McpOAuthOptions>
    {
        public McpOAuthOptions CurrentValue => value;

        public McpOAuthOptions Get(string? name) => value;

        public IDisposable? OnChange(Action<McpOAuthOptions, string?> listener) => null;
    }
}
