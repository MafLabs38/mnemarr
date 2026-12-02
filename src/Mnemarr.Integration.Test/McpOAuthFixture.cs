using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Mnemarr.Integration.Test;

/// <summary>
/// OAuth on the MCP endpoint (ADR 0051): the 401 points to the protected resource metadata, a token from the configured identity provider for this resource opens <c>/mcp</c> as the account that an administrator linked to
/// its subject, with the role of that account, and nothing else does. The keys keep working.
/// </summary>
public sealed class McpOAuthFixture : IClassFixture<McpOAuthFactory>, IClassFixture<MnemarrFactory>
{
    private readonly McpOAuthFactory _oauth;
    private readonly MnemarrFactory _off;

    public McpOAuthFixture(McpOAuthFactory oauth, MnemarrFactory off)
    {
        _oauth = oauth;
        _off = off;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Jwt(string subject, string? audience = null, string? issuer = null, DateTime? expires = null, SecurityKey? key = null)
    {
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = issuer ?? McpOAuthFactory.Issuer,
            Audience = audience ?? McpOAuthFactory.Resource,
            Claims = new Dictionary<string, object> { ["sub"] = subject, ["preferred_username"] = "the-person" },
            NotBefore = DateTime.UtcNow.AddMinutes(-5),
            Expires = expires ?? DateTime.UtcNow.AddMinutes(10),
            SigningCredentials = new SigningCredentials(key ?? _oauth.SigningKey, SecurityAlgorithms.RsaSha256),
        };
        return new JsonWebTokenHandler().CreateToken(descriptor);
    }

    private static HttpRequestMessage Rpc(string method, object? parameters, string? bearer, int id = 1)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = JsonContent.Create(new { jsonrpc = "2.0", id, method, @params = parameters }) };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        return request;
    }

    private static readonly object Initialize = new { protocolVersion = "2025-06-18", capabilities = new { }, clientInfo = new { name = "claude-ai", version = "1" } };

    /// <summary>An account of a person, linked to a subject (an administrator does it on the Accounts page).</summary>
    private async Task<Guid> LinkedAsync(string role, string subject)
    {
        using var admin = await _oauth.SignedInClientAsync();
        var id = await Callers.CreateAsync(admin, new { name = Callers.Unique(role.ToLowerInvariant()), kind = "User", role, password = Callers.Password });
        (await admin.PutAsJsonAsync($"/api/v1/accounts/{id}/identity", new { subject }, Token)).StatusCode.Should().Be(HttpStatusCode.OK);
        return id;
    }

    private async Task<List<string>> ToolsAsync(string token)
    {
        using var client = _oauth.CreateClient();
        using var response = await client.SendAsync(Rpc("tools/list", null, token), Token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return [.. (await McpRpc.ReadAsync(response, Token))["result"]!["tools"]!.AsArray().Select(tool => tool!["name"]!.GetValue<string>())];
    }

    [Fact]
    public async Task should_point_an_unauthenticated_client_to_the_metadata_of_the_resource()
    {
        using var client = _oauth.CreateClient();

        using var response = await client.SendAsync(Rpc("initialize", Initialize, null), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var challenge = response.Headers.WwwAuthenticate.Should().ContainSingle().Subject;
        challenge.Scheme.Should().Be("Bearer");
        challenge.Parameter.Should().Contain("resource_metadata=\"https://mnemarr.homelab.example/.well-known/oauth-protected-resource/mcp\"", "on the address of the resource, never the Host a proxy rewrote")
            .And.Contain("scope=\"mnemarr-mcp\"");
    }

    [Fact]
    public async Task should_ask_for_a_key_as_before_when_oauth_is_off()
    {
        using var client = _off.CreateClient();

        using var response = await client.SendAsync(Rpc("initialize", Initialize, null), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Headers.WwwAuthenticate.Should().ContainSingle().Which.Parameter.Should().NotContain("resource_metadata");
    }

    [Theory]
    [InlineData("/.well-known/oauth-protected-resource/mcp")]
    [InlineData("/.well-known/oauth-protected-resource")]
    public async Task should_serve_the_metadata_without_signing_in(string path)
    {
        using var client = _oauth.CreateClient();

        var metadata = await client.GetFromJsonAsync<JsonElement>(path, Token);

        metadata.GetProperty("resource").GetString().Should().Be(McpOAuthFactory.Resource);
        metadata.GetProperty("authorization_servers").EnumerateArray().Select(server => server.GetString()).Should().Equal(McpOAuthFactory.Issuer);
        metadata.GetProperty("scopes_supported").EnumerateArray().Select(scope => scope.GetString()).Should().Equal("mnemarr-mcp");
    }

    [Fact]
    public async Task should_answer_as_the_account_linked_to_the_subject_with_its_role_and_without_the_header_of_a_browser()
    {
        await LinkedAsync("Admin", "subject-admin");
        await LinkedAsync("Reader", "subject-reader");

        var admin = await ToolsAsync(Jwt("subject-admin"));
        var reader = await ToolsAsync(Jwt("subject-reader"));

        admin.Should().Contain(["list_sources", "search", "get_status"], "the role of the account is what the token may");
        reader.Should().Contain(["list_sources", "search"]).And.NotContain("get_status");
    }

    [Fact]
    public async Task should_call_a_tool_as_the_linked_account_and_say_in_the_audit_who_it_was_and_that_it_came_by_oauth()
    {
        var id = await LinkedAsync("Admin", "subject-caller");
        using var admin = await _oauth.SignedInClientAsync();
        var name = (await admin.GetFromJsonAsync<JsonElement>($"/api/v1/accounts/{id}", Token)).GetProperty("name").GetString()!;
        var machine = Callers.Unique("asked");
        using var client = _oauth.CreateClient();

        using var response = await client.SendAsync(Rpc("tools/call", new { name = "request_collector_enrolment", arguments = new { machine } }, Jwt("subject-caller")), Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await McpRpc.ReadAsync(response, Token))["result"]!["isError"].Should().BeNull();
        var audit = await admin.GetFromJsonAsync<JsonElement>("/api/v1/audit?limit=200", Token);
        audit.EnumerateArray().Should().Contain(entry => entry.GetProperty("actor").GetString() == $"{name} (via oauth)" && entry.GetProperty("target").GetString()!.Contains(machine, StringComparison.Ordinal),
            "the call is the account's, and the audit says that it came by a token");
    }

    [Fact]
    public async Task should_refuse_a_token_whose_subject_is_linked_to_nobody_and_tell_the_administrator_which_subject_it_was()
    {
        using var client = _oauth.CreateClient();

        using var response = await client.SendAsync(Rpc("tools/list", null, Jwt("subject-stranger")), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        using var admin = await _oauth.SignedInClientAsync();
        var audit = await admin.GetStringAsync("/api/v1/audit?take=50", Token);
        audit.Should().Contain("mcp.oauth-unlinked").And.Contain("subject-stranger");
    }

    [Fact]
    public async Task should_refuse_a_token_of_a_disabled_account_and_give_the_account_back_when_it_is_enabled_again()
    {
        var id = await LinkedAsync("Reader", "subject-disabled");
        using var admin = await _oauth.SignedInClientAsync();
        using var client = _oauth.CreateClient();

        (await admin.PutAsJsonAsync($"/api/v1/accounts/{id}", new { role = "Reader", enabled = false }, Token)).EnsureSuccessStatusCode();
        using var refused = await client.SendAsync(Rpc("tools/list", null, Jwt("subject-disabled")), Token);
        (await admin.PutAsJsonAsync($"/api/v1/accounts/{id}", new { role = "Reader", enabled = true }, Token)).EnsureSuccessStatusCode();
        using var back = await client.SendAsync(Rpc("tools/list", null, Jwt("subject-disabled")), Token);

        refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        back.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task should_refuse_what_is_not_a_token_of_this_identity_provider_for_this_resource()
    {
        await LinkedAsync("Admin", "subject-strict");
        using var client = _oauth.CreateClient();
        var stranger = new RsaSecurityKey(System.Security.Cryptography.RSA.Create(2048)) { KeyId = "idp-key" };

        var tokens = new Dictionary<string, string>
        {
            ["another audience"] = Jwt("subject-strict", audience: "https://portarr-mcp.homelab.example/mcp"),
            ["another issuer"] = Jwt("subject-strict", issuer: "https://evil.example/realms/home"),
            ["expired"] = Jwt("subject-strict", expires: DateTime.UtcNow.AddMinutes(-10)),
            ["another key"] = Jwt("subject-strict", key: stranger),
            ["no signature at all (alg none)"] = "eyJhbGciOiJub25lIn0.e30.",
        };

        foreach (var (why, token) in tokens)
        {
            using var response = await client.SendAsync(Rpc("tools/list", null, token), Token);
            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized, $"a token with {why} is not the identity provider's");
        }
    }

    [Fact]
    public async Task should_still_ask_for_the_header_of_a_browser_when_the_request_rides_on_a_cookie_whatever_bearer_comes_with_it()
    {
        using var browser = await _oauth.SignedInClientAsync();
        browser.DefaultRequestHeaders.Remove("X-Mnemarr-Request");

        using var response = await browser.SendAsync(Rpc("tools/list", null, "eyJhbGciOiJub25lIn0.e30.x"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden, "a bearer shaped like a token must not lift the protection of a session cookie");
    }

    [Fact]
    public void should_hold_to_a_short_list_the_endpoints_that_answer_without_signing_in_with_oauth_on_as_with_it_off()
    {
        static string[] Anonymous(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory) =>
            [.. factory.Services.GetRequiredService<Microsoft.AspNetCore.Routing.EndpointDataSource>().Endpoints.OfType<Microsoft.AspNetCore.Routing.RouteEndpoint>()
                .Where(endpoint => endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Authorization.IAllowAnonymous>() is not null)
                .Select(endpoint => endpoint.RoutePattern.RawText!)
                .Order(StringComparer.Ordinal)];

        Anonymous(_oauth).Should().Equal([.. Anonymous(_off).Append("/.well-known/oauth-protected-resource").Append("/.well-known/oauth-protected-resource/mcp").Order(StringComparer.Ordinal)],
            "OAuth adds the description of the resource, which is public by design, and nothing else");
    }

    [Fact]
    public async Task should_say_that_a_link_made_at_another_identity_provider_is_not_the_current_one()
    {
        var id = await LinkedAsync("Reader", "subject-moved");
        _oauth.Services.GetRequiredService<Mnemarr.Core.Accounts.IAccountIdentityStore>()
            .Link(id, new Mnemarr.Core.Accounts.AccountIdentity("https://old.homelab.example/realms/home", "subject-moved", DateTimeOffset.UtcNow));
        using var admin = await _oauth.SignedInClientAsync();

        var account = await admin.GetFromJsonAsync<JsonElement>($"/api/v1/accounts/{id}", Token);

        account.GetProperty("identity").GetProperty("current").GetBoolean().Should().BeFalse("the page tells the administrator to link again");
        using var response = await _oauth.CreateClient().SendAsync(Rpc("tools/list", null, Jwt("subject-moved")), Token);
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden, "a link made elsewhere opens nothing here");
    }

    [Fact]
    public async Task should_not_call_a_link_foreign_when_oauth_is_off()
    {
        using var admin = await _off.SignedInClientAsync();
        var id = await Callers.CreateAsync(admin, new { name = Callers.Unique("linked"), kind = "User", role = "Reader", password = Callers.Password });
        _off.Services.GetRequiredService<Mnemarr.Core.Accounts.IAccountIdentityStore>()
            .Link(id, new Mnemarr.Core.Accounts.AccountIdentity("https://idp.homelab.example/realms/home", "subject-off", DateTimeOffset.UtcNow));

        var account = await admin.GetFromJsonAsync<JsonElement>($"/api/v1/accounts/{id}", Token);

        account.GetProperty("identity").GetProperty("current").GetBoolean().Should().BeTrue("there is no provider to compare with, and the link waits");
    }

    [Fact]
    public async Task should_open_the_mcp_endpoint_and_nothing_else_to_a_token()
    {
        await LinkedAsync("Admin", "subject-narrow");
        using var client = _oauth.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/accounts");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Jwt("subject-narrow"));

        using var response = await client.SendAsync(request, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "a token reaches /mcp only: the REST API takes a session or a key");
    }

    [Fact]
    public async Task should_keep_the_keys_working_next_to_the_tokens()
    {
        var callers = await Callers.ForAsync(_oauth);

        using var response = await callers["Assistant"].SendAsync(Rpc("tools/list", null, null), Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task should_link_an_identity_to_the_account_of_a_person_once_and_show_it_with_the_account()
    {
        var one = await LinkedAsync("Operator", "subject-once");
        using var admin = await _oauth.SignedInClientAsync();
        var other = await Callers.CreateAsync(admin, new { name = Callers.Unique("other"), kind = "User", role = "Reader", password = Callers.Password });
        var service = await Callers.CreateAsync(admin, new { name = Callers.Unique("service"), kind = "Service", role = "Assistant" });

        var taken = await admin.PutAsJsonAsync($"/api/v1/accounts/{other}/identity", new { subject = "subject-once" }, Token);
        var forService = await admin.PutAsJsonAsync($"/api/v1/accounts/{service}/identity", new { subject = "subject-service" }, Token);
        var empty = await admin.PutAsJsonAsync($"/api/v1/accounts/{other}/identity", new { subject = "  " }, Token);
        var shown = await admin.GetFromJsonAsync<JsonElement>($"/api/v1/accounts/{one}", Token);
        var unlinked = await admin.DeleteAsync($"/api/v1/accounts/{one}/identity", Token);
        var gone = await admin.GetFromJsonAsync<JsonElement>($"/api/v1/accounts/{one}", Token);

        taken.StatusCode.Should().Be(HttpStatusCode.Conflict, "one identity is one account");
        forService.StatusCode.Should().Be(HttpStatusCode.BadRequest, "a service account has keys");
        empty.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        shown.GetProperty("identity").GetProperty("subject").GetString().Should().Be("subject-once");
        shown.GetProperty("identity").GetProperty("issuer").GetString().Should().Be(McpOAuthFactory.Issuer);
        unlinked.StatusCode.Should().Be(HttpStatusCode.NoContent);
        gone.GetProperty("identity").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task should_say_that_oauth_is_off_when_an_identity_is_linked_on_a_host_that_has_no_identity_provider()
    {
        using var admin = await _off.SignedInClientAsync();
        var person = await Callers.CreateAsync(admin, new { name = Callers.Unique("person"), kind = "User", role = "Reader", password = Callers.Password });

        var response = await admin.PutAsJsonAsync($"/api/v1/accounts/{person}/identity", new { subject = "subject-off" }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.Content.ReadAsStringAsync(Token)).Should().Contain("OAuth is off");
    }

    [Fact]
    public async Task should_let_only_those_who_manage_the_accounts_link_an_identity()
    {
        var callers = await Callers.ForAsync(_oauth);

        var response = await callers["Reader"].PutAsJsonAsync($"/api/v1/accounts/{callers.IdOf("Reader")}/identity", new { subject = "subject-self" }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden, "a person cannot link themselves to a subject");
    }
}
