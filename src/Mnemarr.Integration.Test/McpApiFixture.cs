using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Mnemarr.Integration.Test;

/// <summary>The MCP server over HTTP: the protocol, what each key sees, and the tools that write only when the operator allows them.</summary>
public sealed class McpApiFixture : IClassFixture<MnemarrFactory>, IClassFixture<McpWriteFactory>
{
    private readonly MnemarrFactory _readOnly;
    private readonly McpWriteFactory _writable;

    public McpApiFixture(MnemarrFactory readOnly, McpWriteFactory writable)
    {
        _readOnly = readOnly;
        _writable = writable;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<HttpClient> KeyAsync(MnemarrFactoryBase factory, string role, Guid? onlySource = null)
    {
        using var admin = await factory.SignedInClientAsync();
        var account = await Callers.CreateAsync(admin, new { name = Callers.Unique(role.ToLowerInvariant()), kind = "Service", role });
        var response = await admin.PostAsJsonAsync($"/api/v1/accounts/{account}/keys", new { name = "mcp", sources = onlySource is { } id ? new[] { id } : null }, Token);
        return factory.CreateKeyClient((await response.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("secret").GetString()!);
    }

    private static async Task<Guid> SourceAsync(MnemarrFactoryBase factory, string name, string mode, params (string Path, string Text)[] notes)
    {
        using var admin = await factory.SignedInClientAsync();
        var folder = Path.Combine(factory.DataFolder, "sources", name);
        foreach (var (path, text) in notes)
        {
            var file = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text);
        }

        Directory.CreateDirectory(folder);
        var created = await admin.PostAsJsonAsync("/api/v1/sources", new { name, kind = "Knowledge", mode, path = folder }, Token);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("id").GetGuid();
        (await admin.PostAsync($"/api/v1/sources/{id}/index", null, Token)).StatusCode.Should().Be(HttpStatusCode.OK);
        return id;
    }

    private static Task<JsonNode> RpcAsync(HttpClient client, string method, object? parameters = null, int id = 1) => McpRpc.CallAsync(client, method, parameters, id, Token);

    private static async Task<(bool IsError, JsonNode Content)> CallAsync(HttpClient client, string tool, object arguments)
    {
        var reply = await RpcAsync(client, "tools/call", new { name = tool, arguments });
        if (reply["error"] is { } failure)
        {
            // A call the protocol itself refuses (a message that is not a call): told as an error with its words.
            return (true, JsonValue.Create(failure["message"]!.GetValue<string>())!);
        }

        var result = reply["result"]!;
        var text = result["content"]![0]!["text"]!.GetValue<string>();
        var isError = result["isError"]?.GetValue<bool>() == true;
        return (isError, isError ? JsonValue.Create(text)! : JsonNode.Parse(text)!);
    }

    private static string[] ToolNames(JsonNode reply) => [.. reply["result"]!["tools"]!.AsArray().Select(tool => tool!["name"]!.GetValue<string>())];

    [Fact]
    public async Task should_answer_nobody_who_is_not_signed_in()
    {
        using var anonymous = _readOnly.CreateBrowserClient();

        var response = await McpRpc.PostAsync(anonymous, new { jsonrpc = "2.0", id = 1, method = "ping" }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task should_refuse_an_initialize_that_is_not_one_and_never_let_a_proxy_keep_an_answer()
    {
        using var client = await KeyAsync(_readOnly, "Reader");

        var malformed = await McpRpc.PostAsync(client, new { jsonrpc = "2.0", id = 1, method = "initialize", @params = new { protocolVersion = 5 } }, Token);
        var valid = await McpRpc.PostAsync(client, new { jsonrpc = "2.0", id = 1, method = "initialize", @params = new { protocolVersion = "2025-06-18", capabilities = new { }, clientInfo = new { name = "test", version = "1" } } }, Token);

        malformed.IsSuccessStatusCode.Should().BeFalse("a handshake with no capabilities and a version that is not text is not taken for one");
        valid.StatusCode.Should().Be(HttpStatusCode.OK);
        valid.Headers.CacheControl!.NoStore.Should().BeTrue("an answer that holds what a key may read is never kept by a proxy");
    }

    [Fact]
    public async Task should_dispatch_every_tool_it_offers_and_none_to_a_deletion_by_default()
    {
        await SourceAsync(_writable, Callers.Unique("vault"), "ReadWrite");
        using var client = await KeyAsync(_writable, "Assistant");
        var listed = await RpcAsync(client, "tools/list", new { });

        foreach (var name in ToolNames(listed))
        {
            var attempt = await CallAsync(client, name, new { });
            attempt.Content.ToJsonString().Should().NotContain("no such tool", $"{name} has a case of its own");
        }

        (await CallAsync(client, "drop_database", new { })).IsError.Should().BeTrue();
    }

    [Fact]
    public async Task should_not_take_a_cross_site_request_that_rides_on_a_session_cookie()
    {
        using var browser = await _writable.SignedInClientAsync();
        browser.DefaultRequestHeaders.Remove("X-Mnemarr-Request");
        var forged = new StringContent("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}", System.Text.Encoding.UTF8, "text/plain");

        var response = await McpRpc.PostRawAsync(browser, forged, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden, "a form from another site cannot add the header, and must not reach the tools with the person's cookie");
    }

    [Fact]
    public async Task should_take_only_json()
    {
        using var client = await KeyAsync(_readOnly, "Reader");

        var response = await McpRpc.PostRawAsync(client, new StringContent("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}", System.Text.Encoding.UTF8, "text/plain"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
    }

    [Fact]
    public async Task should_speak_the_protocol_initialize_ping_notifications_and_what_it_does_not_offer()
    {
        using var client = await KeyAsync(_readOnly, "Reader");

        var initialized = await RpcAsync(client, "initialize", new { protocolVersion = "2025-03-26", capabilities = new { }, clientInfo = new { name = "test", version = "1" } });
        var unknownVersion = await RpcAsync(client, "initialize", new { protocolVersion = "1999-01-01", capabilities = new { }, clientInfo = new { name = "test", version = "1" } });
        var ping = await RpcAsync(client, "ping");
        var unknown = await RpcAsync(client, "resources/list");
        var notification = await McpRpc.PostAsync(client, new { jsonrpc = "2.0", method = "notifications/initialized" }, Token);
        var get = await client.GetAsync("/mcp", Token);
        var garbage = await McpRpc.PostRawAsync(client, new StringContent("{not json", System.Text.Encoding.UTF8, "application/json"), Token);

        initialized["result"]!["protocolVersion"]!.GetValue<string>().Should().Be("2025-03-26");
        initialized["result"]!["capabilities"]!["tools"].Should().NotBeNull();
        initialized["result"]!["serverInfo"]!["name"]!.GetValue<string>().Should().Be("mnemarr");
        unknownVersion["result"]!["protocolVersion"]!.GetValue<string>().Should().NotBe("1999-01-01", "a version the server does not know is answered with one it knows");
        ping["result"].Should().NotBeNull();
        unknown["error"]!["code"]!.GetValue<int>().Should().Be(-32601);
        notification.StatusCode.Should().Be(HttpStatusCode.Accepted);
        new[] { HttpStatusCode.MethodNotAllowed, HttpStatusCode.NotFound }.Should().Contain(get.StatusCode, "the server opens no stream of its own and keeps no session: only POST answers");
        garbage.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task should_offer_each_key_only_the_tools_its_permissions_allow_and_no_writing_tool_unless_the_operator_turned_them_on()
    {
        using var reader = await KeyAsync(_readOnly, "Reader");
        using var assistant = await KeyAsync(_readOnly, "Assistant");
        using var collector = await KeyAsync(_readOnly, "Collector");
        using var writingAssistant = await KeyAsync(_writable, "Assistant");
        using var writingReader = await KeyAsync(_writable, "Reader");

        var readerTools = ToolNames(await RpcAsync(reader, "tools/list"));
        var assistantTools = ToolNames(await RpcAsync(assistant, "tools/list"));
        var collectorTools = ToolNames(await RpcAsync(collector, "tools/list"));
        var writingTools = ToolNames(await RpcAsync(writingAssistant, "tools/list"));
        var writingReaderTools = ToolNames(await RpcAsync(writingReader, "tools/list"));

        string[] reading = ["list_sources", "search", "list_notes", "read_note", "list_tags", "list_ideas", "get_idea", "get_conflicts"];
        readerTools.Should().BeEquivalentTo(reading);
        assistantTools.Should().BeEquivalentTo([.. reading, "request_collector_enrolment"], "the write tools are off by default, and asking for a machine needs a person's approval anyway");
        collectorTools.Should().BeEmpty();
        writingTools.Should().BeEquivalentTo([.. reading, "request_collector_enrolment", "create_note", "update_note", "append_to_note", "rename_note", "delete_note", "create_idea", "update_idea", "write_idea_file", "delete_idea_file", "delete_idea", "resolve_conflicts"]);
        writingReaderTools.Should().BeEquivalentTo(reading, "a role that cannot write does not get the tools, whatever the switch says");
    }

    [Fact]
    public async Task should_search_list_and_read_what_the_key_may_and_nothing_of_the_other_sources()
    {
        var mine = await SourceAsync(_readOnly, Callers.Unique("mine"), "ReadOnly", ("Topic/Docker.md", "# Docker\nImages are made of layers. #infra\n"));
        var other = await SourceAsync(_readOnly, Callers.Unique("other"), "ReadOnly", ("secret.md", "# Secret\nlayers in the other source\n"));
        using var all = await KeyAsync(_readOnly, "Reader");
        using var scoped = await KeyAsync(_readOnly, "Reader", mine);

        var sources = await CallAsync(scoped, "list_sources", new { });
        var hits = await CallAsync(scoped, "search", new { query = "layers" });
        var allHits = await CallAsync(all, "search", new { query = "layers" });
        var notes = await CallAsync(scoped, "list_notes", new { });
        var read = await CallAsync(scoped, "read_note", new { source = mine.ToString(), path = "Topic/Docker.md" });
        var hidden = await CallAsync(scoped, "read_note", new { source = other.ToString(), path = "secret.md" });
        var tags = await CallAsync(scoped, "list_tags", new { });

        sources.Content.AsArray().Should().ContainSingle().Which!["writable"]!.GetValue<bool>().Should().BeFalse();
        hits.Content.AsArray().Select(hit => hit!["path"]!.GetValue<string>()).Should().Equal("Topic/Docker.md");
        allHits.Content.AsArray().Count.Should().BeGreaterThanOrEqualTo(2);
        notes.Content["notes"]!.AsArray().Select(note => note!["path"]!.GetValue<string>()).Should().Equal("Topic/Docker.md");
        read.Content["content"]!.GetValue<string>().Should().Contain("layers");
        read.Content["version"]!.GetValue<string>().Should().HaveLength(64);
        hidden.IsError.Should().BeTrue("a source out of scope is absent");
        tags.Content["tags"]!.AsArray().Select(tag => tag!["tag"]!.GetValue<string>()).Should().Contain("infra");
    }

    [Fact]
    public async Task should_read_the_end_of_a_note_longer_than_a_page_in_windows()
    {
        var line = new string('w', 99) + "\n";
        var conversation = "# Long\n" + string.Concat(Enumerable.Repeat(line, 6_000)) + "The very last words: zymurgy.\n";
        var id = await SourceAsync(_readOnly, Callers.Unique("long"), "ReadOnly", ("chats/long.md", conversation));
        using var key = await KeyAsync(_readOnly, "Reader", id);

        var tail = await CallAsync(key, "read_note", new { source = id.ToString(), path = "chats/long.md", tail = true });

        tail.Content["content"]!.GetValue<string>().Should().Contain("zymurgy", "an assistant reads the end of a conversation, whatever its length");
        tail.Content["totalChars"]!.GetValue<int>().Should().BeGreaterThan(Mnemarr.Core.Notes.NoteReader.PageChars, "the note is longer than a page of the interface and is read whole all the same");
    }

    [Fact]
    public async Task should_search_with_topics_left_out_and_a_share_per_note()
    {
        var parts = string.Concat(Enumerable.Range(0, 6).Select(index => $"## Part {index}\nThe quasar number {index}.\n"));
        var id = await SourceAsync(_readOnly, Callers.Unique("shares"), "ReadOnly", ("chats/long.md", "# Long\nThe quasar.\n"), ("notes/many.md", "# Many\n" + parts), ("ideas/one.md", "# One\nThe quasar.\n"));
        using var key = await KeyAsync(_readOnly, "Reader", id);

        var shared = await CallAsync(key, "search", new { query = "quasar" });
        var one = await CallAsync(key, "search", new { query = "quasar", per_note = 1 });
        var without = await CallAsync(key, "search", new { query = "quasar", exclude_topic = "notes, chats" });
        var within = await CallAsync(key, "search", new { query = "quasar", topic = "ideas,chats" });
        var empty = await CallAsync(key, "search", new { query = "quasar", topic = ",", exclude_topic = "" });
        var clamped = await CallAsync(key, "search", new { query = "quasar", per_note = 0 });
        var lifted = await CallAsync(key, "search", new { query = "quasar", per_note = 100 });

        Paths(shared).Count(path => path == "notes/many.md").Should().Be(3);
        Paths(one).Should().BeEquivalentTo("chats/long.md", "notes/many.md", "ideas/one.md");
        Paths(without).Should().Equal("ideas/one.md");
        Paths(within).Should().BeEquivalentTo("ideas/one.md", "chats/long.md");
        Paths(empty).Should().HaveCountGreaterThanOrEqualTo(3, "a topic that is only a comma is no filter, not a filter that matches nothing");
        Paths(clamped).Count(path => path == "notes/many.md").Should().Be(1, "a share of 0 is the least there is, 1");
        Paths(lifted).Count(path => path == "notes/many.md").Should().Be(6, "a share above the maximum is the maximum, which lifts it for six passages");

        static IEnumerable<string> Paths((bool IsError, JsonNode Content) result) => result.Content.AsArray().Select(hit => hit!["path"]!.GetValue<string>());
    }

    [Fact]
    public async Task should_answer_a_refusal_as_a_tool_error_the_assistant_can_read_and_never_as_a_failure_of_the_protocol()
    {
        using var client = await KeyAsync(_writable, "Assistant");
        await SourceAsync(_writable, Callers.Unique("vault"), "ReadWrite");

        var missingArgument = await CallAsync(client, "search", new { });
        var unknownSource = await CallAsync(client, "read_note", new { source = "nope", path = "a.md" });
        var unknownTool = await RpcAsync(client, "tools/call", new { name = "drop_database", arguments = new { } });
        var noName = await RpcAsync(client, "tools/call", new { });

        missingArgument.IsError.Should().BeTrue();
        missingArgument.Content.GetValue<string>().Should().Contain("query");
        unknownSource.IsError.Should().BeTrue();
        (unknownTool["error"] is not null || unknownTool["result"]?["isError"]?.GetValue<bool>() == true).Should().BeTrue("a tool that does not exist answers with an error, and nothing ran");
        noName["error"].Should().NotBeNull("a call that names no tool is an error of the protocol, and nothing ran");
    }

    [Fact]
    public async Task should_not_call_a_writing_tool_when_the_operator_did_not_turn_them_on()
    {
        using var client = await KeyAsync(_readOnly, "Assistant");
        var name = Callers.Unique("vault");
        await SourceAsync(_readOnly, name, "ReadWrite");

        var attempt = await CallAsync(client, "create_note", new { source = name, path = "a.md", content = "# A" });

        attempt.IsError.Should().BeTrue();
        File.Exists(Path.Combine(_readOnly.DataFolder, "sources", name, "a.md")).Should().BeFalse();
    }

    [Fact]
    public async Task should_not_write_outside_the_scope_of_a_key_nor_with_a_role_that_cannot_write()
    {
        var mine = await SourceAsync(_writable, Callers.Unique("mine"), "ReadWrite");
        var otherName = Callers.Unique("other");
        var other = await SourceAsync(_writable, otherName, "ReadWrite");
        using var scoped = await KeyAsync(_writable, "Assistant", mine);
        using var reader = await KeyAsync(_writable, "Reader");

        var outside = await CallAsync(scoped, "create_note", new { source = other.ToString(), path = "a.md", content = "# A" });
        var byReader = await CallAsync(reader, "create_note", new { source = other.ToString(), path = "b.md", content = "# B" });

        outside.IsError.Should().BeTrue("a source out of the scope of the key is absent");
        byReader.IsError.Should().BeTrue("a tool a role may not use cannot be called, listed or not");
        Directory.EnumerateFiles(Path.Combine(_writable.DataFolder, "sources", otherName)).Should().BeEmpty();
    }

    [Fact]
    public async Task should_write_through_the_tools_when_allowed_with_a_version_to_send_back_and_a_trail_in_the_audit_log()
    {
        using var client = await KeyAsync(_writable, "Assistant");
        var name = Callers.Unique("vault");
        await SourceAsync(_writable, name, "ReadWrite", ("Index.md", "# Index\n[[Docker]]\n"));

        var created = await CallAsync(client, "create_note", new { source = name, path = "Docker.md", content = "# Docker\nfirst\n" });
        var read = await CallAsync(client, "read_note", new { source = name, path = "Docker.md" });
        var version = read.Content["version"]!.GetValue<string>();
        var updated = await CallAsync(client, "update_note", new { source = name, path = "Docker.md", content = "# Docker\nsecond\n", version });
        var stale = await CallAsync(client, "update_note", new { source = name, path = "Docker.md", content = "# lost", version });
        var appended = await CallAsync(client, "append_to_note", new { source = name, path = "Docker.md", text = "third" });
        var renamed = await CallAsync(client, "rename_note", new { source = name, from = "Docker.md", to = "Engine.md" });
        var removed = await CallAsync(client, "delete_note", new { source = name, path = "Engine.md" });

        created.IsError.Should().BeFalse();
        updated.IsError.Should().BeFalse();
        stale.IsError.Should().BeTrue("the note changed since it was read");
        stale.Content.GetValue<string>().Should().Contain("changed");
        appended.IsError.Should().BeFalse();
        renamed.Content["notesRewritten"]!.GetValue<int>().Should().Be(1);
        removed.IsError.Should().BeFalse();
        File.ReadAllText(Path.Combine(_writable.DataFolder, "sources", name, "Index.md")).Should().Be("# Index\n[[Engine]]\n");
        File.Exists(Path.Combine(_writable.DataFolder, "sources", name, "Engine.md")).Should().BeFalse();
        using var admin = await _writable.SignedInClientAsync();
        (await admin.GetStringAsync("/api/v1/audit?action=note.updated", Token)).Should().Contain("Docker.md");
    }

    [Fact]
    public async Task should_not_write_in_a_source_that_is_read_only_even_through_a_tool()
    {
        using var client = await KeyAsync(_writable, "Assistant");
        var name = Callers.Unique("closed");
        await SourceAsync(_writable, name, "ReadOnly");

        var attempt = await CallAsync(client, "create_note", new { source = name, path = "a.md", content = "# A" });

        attempt.IsError.Should().BeTrue();
        attempt.Content.GetValue<string>().Should().Contain("read-only");
    }
}
