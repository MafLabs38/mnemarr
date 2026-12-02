using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Mnemarr.Integration.Test;

/// <summary>The incubator over HTTP and MCP (ADR 0052): one ideas vault, an idea is a folder with its card, the permissions are those of the notes, and the assistant's tools work on the same ideas.</summary>
public sealed class IdeasApiFixture : IClassFixture<McpWriteFactory>
{
    private readonly McpWriteFactory _factory;

    public IdeasApiFixture(McpWriteFactory factory)
    {
        _factory = factory;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<Guid> VaultAsync(string mode = "ReadWrite")
    {
        using var admin = await _factory.SignedInClientAsync();
        var existing = (await admin.GetFromJsonAsync<JsonElement>("/api/v1/sources", Token)).EnumerateArray().FirstOrDefault(s => s.GetProperty("kind").GetString() == "Ideas");
        if (existing.ValueKind == JsonValueKind.Object)
        {
            return existing.GetProperty("id").GetGuid();
        }

        var folder = Directory.CreateDirectory(Path.Combine(_factory.DataFolder, "sources", "ideas-vault")).FullName;
        var response = await admin.PostAsJsonAsync("/api/v1/sources", new { name = "ideas", kind = "Ideas", mode, path = folder }, Token);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("id").GetGuid();
    }

    private async Task<HttpClient> KeyAsync(string role, Guid? onlySource = null)
    {
        using var admin = await _factory.SignedInClientAsync();
        var account = await Callers.CreateAsync(admin, new { name = Callers.Unique(role.ToLowerInvariant()), kind = "Service", role });
        var response = await admin.PostAsJsonAsync($"/api/v1/accounts/{account}/keys", new { name = "ideas", sources = onlySource is { } id ? new[] { id } : null }, Token);
        return _factory.CreateKeyClient((await response.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("secret").GetString()!);
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) => await response.Content.ReadFromJsonAsync<JsonElement>(Token);

    private static async Task<JsonNode> ToolAsync(HttpClient client, string tool, object arguments)
    {
        var reply = await McpRpc.CallAsync(client, "tools/call", new { name = tool, arguments }, 1, Token);
        var result = reply["result"]!;
        var text = result["content"]![0]!["text"]!.GetValue<string>();
        return result["isError"]?.GetValue<bool>() == true ? JsonValue.Create("ERROR: " + text)! : JsonNode.Parse(text)!;
    }

    [Fact]
    public async Task should_create_read_change_and_close_an_idea_through_its_life()
    {
        await VaultAsync();
        using var admin = await _factory.SignedInClientAsync();

        var created = await admin.PostAsJsonAsync("/api/v1/ideas", new { title = "GPS for hikers", pitch = "Simple.", theme = "Mobile", summary = "A map that works offline." }, Token);
        var idea = await JsonAsync(created);
        var slug = idea.GetProperty("slug").GetString()!;
        var patched = await admin.PatchAsJsonAsync($"/api/v1/ideas/{slug}", new { version = idea.GetProperty("version").GetString(), status = "exploring", next = "Try the tiles." }, Token);
        var read = await JsonAsync(await admin.GetAsync($"/api/v1/ideas/{slug}", Token));
        var list = await JsonAsync(await admin.GetAsync("/api/v1/ideas", Token));

        created.StatusCode.Should().Be(HttpStatusCode.Created);
        slug.Should().Be("gps-for-hikers");
        patched.StatusCode.Should().Be(HttpStatusCode.OK);
        read.GetProperty("status").GetString().Should().Be("exploring");
        read.GetProperty("body").GetString().Should().Contain("idea → exploring");
        read.GetProperty("canWrite").GetBoolean().Should().BeTrue();
        list.GetProperty("ideas").EnumerateArray().Select(i => i.GetProperty("slug").GetString()).Should().Contain(slug);
        list.GetProperty("themes").EnumerateArray().Select(t => t.GetString()).Should().Contain("Mobile");
        list.GetProperty("statuses").EnumerateArray().Select(s => s.GetString()).Should().Equal("idea", "exploring", "ready", "in-progress", "paused", "done", "dropped");

        await admin.PatchAsJsonAsync($"/api/v1/ideas/{slug}", new { version = read.GetProperty("version").GetString(), status = "done" }, Token);
        var open = await JsonAsync(await admin.GetAsync("/api/v1/ideas", Token));
        var closed = await JsonAsync(await admin.GetAsync("/api/v1/ideas?includeClosed=true", Token));

        open.GetProperty("ideas").EnumerateArray().Select(i => i.GetProperty("slug").GetString()).Should().NotContain(slug, "a done idea leaves the incubator");
        closed.GetProperty("ideas").EnumerateArray().Select(i => i.GetProperty("slug").GetString()).Should().Contain(slug, "and is still there");
    }

    [Fact]
    public async Task should_refuse_a_change_on_an_old_version_a_bad_status_and_an_idea_that_does_not_exist()
    {
        await VaultAsync();
        using var admin = await _factory.SignedInClientAsync();
        var idea = await JsonAsync(await admin.PostAsJsonAsync("/api/v1/ideas", new { title = "Conflict" }, Token));
        var slug = idea.GetProperty("slug").GetString();
        var version = idea.GetProperty("version").GetString();
        await admin.PatchAsJsonAsync($"/api/v1/ideas/{slug}", new { version, pitch = "first" }, Token);

        var stale = await admin.PatchAsJsonAsync($"/api/v1/ideas/{slug}", new { version, pitch = "second" }, Token);
        var badStatus = await admin.PostAsJsonAsync("/api/v1/ideas", new { title = "Bad", status = "finished" }, Token);
        var missing = await admin.GetAsync("/api/v1/ideas/no-such-idea", Token);
        var traversal = await admin.GetAsync("/api/v1/ideas/..%2Fescape", Token);

        stale.StatusCode.Should().Be(HttpStatusCode.Conflict);
        badStatus.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);
        traversal.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task should_write_and_remove_the_files_of_an_idea_and_the_card_is_not_one_of_them()
    {
        await VaultAsync();
        using var admin = await _factory.SignedInClientAsync();
        var slug = (await JsonAsync(await admin.PostAsJsonAsync("/api/v1/ideas", new { title = "With files" }, Token))).GetProperty("slug").GetString();

        var written = await admin.PutAsJsonAsync($"/api/v1/ideas/{slug}/files/spec.md", new { content = "# Spec" }, Token);
        var card = await admin.PutAsJsonAsync($"/api/v1/ideas/{slug}/files/idea.md", new { content = "overwritten" }, Token);
        var files = (await JsonAsync(await admin.GetAsync($"/api/v1/ideas/{slug}", Token))).GetProperty("files").EnumerateArray().Select(f => f.GetString()).ToList();
        var removed = await admin.DeleteAsync($"/api/v1/ideas/{slug}/files/spec.md", Token);

        written.StatusCode.Should().Be(HttpStatusCode.OK);
        card.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        files.Should().Equal($"{slug}/idea.md", $"{slug}/spec.md");
        removed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await admin.DeleteAsync($"/api/v1/ideas/{slug}", Token)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await admin.GetAsync($"/api/v1/ideas/{slug}", Token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task should_let_a_reader_look_and_not_write_and_hide_the_ideas_from_a_key_scoped_to_another_source()
    {
        var vault = await VaultAsync();
        using var admin = await _factory.SignedInClientAsync();
        await admin.PostAsJsonAsync("/api/v1/ideas", new { title = "Visible to readers" }, Token);
        using var reader = await KeyAsync("Reader");
        using var scoped = await KeyAsync("Assistant", Guid.NewGuid());

        var read = await JsonAsync(await reader.GetAsync("/api/v1/ideas", Token));
        var write = await reader.PostAsJsonAsync("/api/v1/ideas", new { title = "No" }, Token);
        var hidden = await JsonAsync(await scoped.GetAsync("/api/v1/ideas", Token));

        vault.Should().NotBeEmpty();
        read.GetProperty("ideas").GetArrayLength().Should().BeGreaterThan(0);
        read.GetProperty("canWrite").GetBoolean().Should().BeFalse();
        write.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        hidden.GetProperty("vault").GetBoolean().Should().BeFalse("a key that cannot reach the ideas vault does not see it");
    }

    [Fact]
    public async Task should_answer_a_key_scoped_to_another_source_as_if_there_were_no_ideas_vault_for_every_call_and_tool()
    {
        await VaultAsync();
        using var admin = await _factory.SignedInClientAsync();
        var slug = (await JsonAsync(await admin.PostAsJsonAsync("/api/v1/ideas", new { title = "Out of reach" }, Token))).GetProperty("slug").GetString();
        using var scoped = await KeyAsync("Assistant", Guid.NewGuid());

        var read = await scoped.GetAsync($"/api/v1/ideas/{slug}", Token);
        var change = await scoped.PatchAsJsonAsync($"/api/v1/ideas/{slug}", new { version = "x", pitch = "no" }, Token);
        var remove = await scoped.DeleteAsync($"/api/v1/ideas/{slug}", Token);
        var file = await scoped.PutAsJsonAsync($"/api/v1/ideas/{slug}/files/spec.md", new { content = "no" }, Token);
        var create = await scoped.PostAsJsonAsync("/api/v1/ideas", new { title = "No" }, Token);
        var tool = await ToolAsync(scoped, "create_idea", new { title = "No" });

        new[] { read, change, remove, file, create }.Select(r => r.StatusCode).Should().AllBeEquivalentTo(HttpStatusCode.NotFound);
        tool.ToJsonString().Should().Contain("no ideas vault");
    }

    [Fact]
    public async Task should_keep_an_idea_searchable_as_a_note_of_the_ideas_vault()
    {
        await VaultAsync();
        using var admin = await _factory.SignedInClientAsync();
        await admin.PostAsJsonAsync("/api/v1/ideas", new { title = "Findable", summary = "A zeppelin terminal for pigeons." }, Token);

        var hits = await JsonAsync(await admin.GetAsync("/api/v1/search?q=zeppelin", Token));

        hits.ToString().Should().Contain("findable/idea.md");
    }

    [Fact]
    public async Task should_let_an_assistant_work_on_the_same_ideas_with_the_tools()
    {
        await VaultAsync();
        using var assistant = await KeyAsync("Assistant");

        var created = await ToolAsync(assistant, "create_idea", new { title = "From the assistant", pitch = "Said in a sentence.", theme = "Voice" });
        var slug = created["slug"]!.GetValue<string>();
        var updated = await ToolAsync(assistant, "update_idea", new { slug, status = "ready", next = "Write the spec." });
        var file = await ToolAsync(assistant, "write_idea_file", new { slug, name = "spec.md", content = "# Spec" });
        var listed = await ToolAsync(assistant, "list_ideas", new { theme = "Voice" });
        var got = await ToolAsync(assistant, "get_idea", new { slug });
        var onCard = await ToolAsync(assistant, "write_idea_file", new { slug, name = "idea.md", content = "x" });
        var removed = await ToolAsync(assistant, "delete_idea", new { slug });

        updated["status"]!.GetValue<string>().Should().Be("ready");
        file["path"]!.GetValue<string>().Should().Be($"{slug}/spec.md");
        listed["ideas"]!.AsArray().Select(i => i!["slug"]!.GetValue<string>()).Should().Contain(slug);
        got["idea"]!["files"]!.AsArray().Select(f => f!.GetValue<string>()).Should().Contain($"{slug}/spec.md");
        got["source"]!.GetValue<string>().Should().Be("ideas");
        onCard.ToJsonString().Should().Contain("never idea.md");
        removed["removed"]!.GetValue<bool>().Should().BeTrue();
    }

    [Fact]
    public async Task should_not_offer_the_writing_tools_to_a_reader()
    {
        await VaultAsync();
        using var reader = await KeyAsync("Reader");

        var tools = (await McpRpc.CallAsync(reader, "tools/list", null, 1, Token))["result"]!["tools"]!.AsArray().Select(t => t!["name"]!.GetValue<string>()).ToList();

        tools.Should().Contain(["list_ideas", "get_idea"]).And.NotContain(["create_idea", "update_idea", "write_idea_file", "delete_idea_file", "delete_idea"]);
    }
}

/// <summary>An installation starts with no ideas vault, and has at most one.</summary>
public sealed class IdeasVaultFixture : IClassFixture<MnemarrFactory>
{
    private readonly MnemarrFactory _factory;

    public IdeasVaultFixture(MnemarrFactory factory)
    {
        _factory = factory;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) => await response.Content.ReadFromJsonAsync<JsonElement>(Token);

    [Fact]
    public async Task should_say_that_there_is_no_ideas_vault_before_one_is_declared_and_keep_a_second_one_out()
    {
        using var admin = await _factory.SignedInClientAsync();

        var before = await JsonAsync(await admin.GetAsync("/api/v1/ideas", Token));
        var vault = Directory.CreateDirectory(Path.Combine(_factory.DataFolder, "sources", "ideas-one")).FullName;
        (await admin.PostAsJsonAsync("/api/v1/sources", new { name = "ideas", kind = "Ideas", mode = "ReadWrite", path = vault }, Token)).StatusCode.Should().Be(HttpStatusCode.Created);
        var second = await admin.PostAsJsonAsync("/api/v1/sources", new { name = "ideas-two", kind = "Ideas", mode = "ReadWrite", path = Directory.CreateDirectory(Path.Combine(_factory.DataFolder, "sources", "ideas-two")).FullName }, Token);

        before.GetProperty("vault").GetBoolean().Should().BeFalse();
        before.GetProperty("ideas").GetArrayLength().Should().Be(0);
        second.IsSuccessStatusCode.Should().BeFalse("there is at most one ideas vault");
    }
}
