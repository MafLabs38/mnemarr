using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mnemarr.Core.Git;

namespace Mnemarr.Integration.Test;

/// <summary>The git flow of a vault (ADR 0054): the conflicts of a Git source, read in three versions and settled in one merge commit, by the REST API and by MCP, under the permissions of the notes.</summary>
public sealed class ConflictsApiFixture : IClassFixture<McpWriteFactory>, IClassFixture<MnemarrFactory>
{
    private readonly McpWriteFactory _factory;
    private readonly MnemarrFactory _readOnlyTools;

    public ConflictsApiFixture(McpWriteFactory factory, MnemarrFactory readOnlyTools)
    {
        _factory = factory;
        _readOnlyTools = readOnlyTools;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static GitConflicts Conflict() => new("remote9", [new GitConflictFile("course/rsa.md", "# RSA\n", "# RSA\nours\n", "# RSA\ntheirs\n", ByHand: false)]);

    private async Task<Guid> DeclareAsync(HttpClient admin, string mode = "ReadWrite")
    {
        var name = Callers.Unique("vault");
        var path = Path.Combine(_factory.DataFolder, "sources", name);
        Directory.CreateDirectory(path);
        var created = await admin.PostAsJsonAsync("/api/v1/sources", new { name, kind = "Knowledge", mode, path, repository = new { url = "https://github.example/org/notes", branch = "main", credential = "github" } }, Token);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await created.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("id").GetGuid();
    }

    private static async Task<HttpClient> KeyAsync(MnemarrFactoryBase factory, string role)
    {
        using var admin = await factory.SignedInClientAsync();
        var account = await Callers.CreateAsync(admin, new { name = Callers.Unique(role.ToLowerInvariant()), kind = "Service", role });
        return factory.CreateKeyClient(await Callers.CreateKeyAsync(admin, account));
    }

    private static async Task<(bool IsError, JsonNode Content)> CallAsync(HttpClient client, string tool, object arguments)
    {
        var result = (await McpRpc.CallAsync(client, "tools/call", new { name = tool, arguments }, 1, Token))["result"]!;
        var text = result["content"]![0]!["text"]!.GetValue<string>();
        var isError = result["isError"]?.GetValue<bool>() == true;
        return (isError, isError ? JsonValue.Create(text)! : JsonNode.Parse(text)!);
    }

    private static async Task<List<string>> ToolsAsync(HttpClient client) =>
        [.. (await McpRpc.CallAsync(client, "tools/list", null, 1, Token))["result"]!["tools"]!.AsArray().Select(tool => tool!["name"]!.GetValue<string>())];

    [Fact]
    public async Task should_read_the_conflicts_in_their_three_versions()
    {
        using var admin = await _factory.SignedInClientAsync();
        var id = await DeclareAsync(admin);
        _factory.Git.ConflictsResult = Conflict();

        var conflicts = await admin.GetFromJsonAsync<JsonElement>($"/api/v1/sources/{id}/conflicts", Token);

        conflicts.GetProperty("remote").GetString().Should().Be("remote9");
        var file = conflicts.GetProperty("files").EnumerateArray().Should().ContainSingle().Subject;
        file.GetProperty("path").GetString().Should().Be("course/rsa.md");
        file.GetProperty("base").GetString().Should().Be("# RSA\n");
        file.GetProperty("ours").GetString().Should().Contain("ours");
        file.GetProperty("theirs").GetString().Should().Contain("theirs");
        file.GetProperty("byHand").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task should_settle_the_conflicts_in_one_merge_that_is_pushed()
    {
        using var admin = await _factory.SignedInClientAsync();
        var id = await DeclareAsync(admin);
        _factory.Git.ResolveFailure = null;

        var response = await admin.PostAsJsonAsync($"/api/v1/sources/{id}/conflicts", new { remote = "remote9", files = new object[] { new { path = "course/rsa.md", content = "# RSA\nboth\n" }, new { path = "course/old.md", remove = true } } }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.Content.ReadFromJsonAsync<JsonElement>(Token);
        result.GetProperty("head").GetString().Should().Be("merged1");
        result.GetProperty("git").GetProperty("pushed").GetBoolean().Should().BeTrue();
        var resolved = _factory.Git.Resolved.Last();
        resolved.ExpectedRemote.Should().Be("remote9");
        resolved.Files["course/rsa.md"].Should().Be("# RSA\nboth\n");
        resolved.Files["course/old.md"].Should().BeNull();
    }

    [Fact]
    public async Task should_refuse_in_fixed_words_a_resolution_that_the_repository_refuses()
    {
        using var admin = await _factory.SignedInClientAsync();
        var id = await DeclareAsync(admin);
        _factory.Git.ResolveFailure = GitFailure.RemoteMoved;
        try
        {
            var response = await admin.PostAsJsonAsync($"/api/v1/sources/{id}/conflicts", new { remote = "remote9", files = new object[] { new { path = "a.md", content = "x" } } }, Token);

            response.StatusCode.Should().Be(HttpStatusCode.Conflict);
            var text = await response.Content.ReadAsStringAsync(Token);
            text.Should().Contain("moved").And.NotContain("/srv/secret");
        }
        finally
        {
            _factory.Git.ResolveFailure = null;
        }
    }

    [Fact]
    public async Task should_not_settle_in_a_source_that_is_read_only_nor_without_a_well_formed_resolution()
    {
        using var admin = await _factory.SignedInClientAsync();
        var readOnly = await DeclareAsync(admin, "ReadOnly");
        var writable = await DeclareAsync(admin);

        var refused = await admin.PostAsJsonAsync($"/api/v1/sources/{readOnly}/conflicts", new { remote = "remote9", files = new object[] { new { path = "a.md", content = "x" } } }, Token);
        var neither = await admin.PostAsJsonAsync($"/api/v1/sources/{writable}/conflicts", new { remote = "remote9", files = new object[] { new { path = "a.md" } } }, Token);

        refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        neither.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task should_let_a_reader_read_the_conflicts_but_not_settle_them()
    {
        using var admin = await _factory.SignedInClientAsync();
        var id = await DeclareAsync(admin);
        var reader = await KeyAsync(_factory, "Reader");

        (await reader.GetAsync($"/api/v1/sources/{id}/conflicts", Token)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await reader.PostAsJsonAsync($"/api/v1/sources/{id}/conflicts", new { remote = "remote9", files = Array.Empty<object>() }, Token)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task should_offer_the_conflict_tools_by_permission_and_the_settling_one_only_when_the_operator_lets_assistants_write()
    {
        var reading = await ToolsAsync(await KeyAsync(_readOnlyTools, "Assistant"));
        var writing = await ToolsAsync(await KeyAsync(_factory, "Assistant"));
        var reader = await ToolsAsync(await KeyAsync(_factory, "Reader"));

        reading.Should().Contain("get_conflicts").And.NotContain("resolve_conflicts");
        writing.Should().Contain(["get_conflicts", "resolve_conflicts"]);
        reader.Should().Contain("get_conflicts").And.NotContain("resolve_conflicts");
    }

    [Fact]
    public async Task should_read_and_settle_the_conflicts_over_mcp()
    {
        using var admin = await _factory.SignedInClientAsync();
        var id = await DeclareAsync(admin);
        var name = (await admin.GetFromJsonAsync<JsonElement>($"/api/v1/sources/{id}", Token)).GetProperty("name").GetString()!;
        var assistant = await KeyAsync(_factory, "Assistant");
        _factory.Git.ConflictsResult = Conflict();
        _factory.Git.ResolveFailure = null;

        var read = await CallAsync(assistant, "get_conflicts", new { source = name });
        var settled = await CallAsync(assistant, "resolve_conflicts", new { source = name, remote = read.Content["remote"]!.GetValue<string>(), files = new[] { new { path = "course/rsa.md", content = "# RSA\nboth\n", remove = false } } });

        read.IsError.Should().BeFalse();
        read.Content["files"]![0]!["theirs"]!.GetValue<string>().Should().Contain("theirs");
        settled.IsError.Should().BeFalse();
        settled.Content["git"]!["pushed"]!.GetValue<bool>().Should().BeTrue();
        _factory.Git.Resolved.Last().Files["course/rsa.md"].Should().Be("# RSA\nboth\n");
    }

    [Fact]
    public async Task should_tell_an_assistant_why_a_resolution_was_refused_as_a_tool_error()
    {
        using var admin = await _factory.SignedInClientAsync();
        var id = await DeclareAsync(admin);
        var name = (await admin.GetFromJsonAsync<JsonElement>($"/api/v1/sources/{id}", Token)).GetProperty("name").GetString()!;
        var assistant = await KeyAsync(_factory, "Assistant");
        _factory.Git.ResolveFailure = GitFailure.RemoteMoved;
        try
        {
            var refused = await CallAsync(assistant, "resolve_conflicts", new { source = name, remote = "remote9", files = new[] { new { path = "a.md", content = "x", remove = false } } });

            refused.IsError.Should().BeTrue();
            refused.Content.GetValue<string>().Should().Contain("moved");
        }
        finally
        {
            _factory.Git.ResolveFailure = null;
        }
    }
}
