using Mnemarr.Core.Configuration;

namespace Mnemarr.Core.Test.Configuration;

/// <summary>A half-set or unsafe OAuth configuration stops the start (ADR 0051), rather than refusing every token later.</summary>
public sealed class McpOAuthOptionsValidatorFixture
{
    private static Microsoft.Extensions.Options.ValidateOptionsResult Validate(McpOAuthOptions options) => new McpOAuthOptionsValidator().Validate(null, options);

    [Fact]
    public void should_accept_no_oauth_at_all_and_a_complete_one()
    {
        Validate(new McpOAuthOptions()).Succeeded.Should().BeTrue();
        Validate(new McpOAuthOptions { Authority = "https://idp.example/realms/home/", Resource = "https://mnemarr.example/mcp" }).Succeeded.Should().BeTrue();
        Validate(new McpOAuthOptions { Authority = "http://localhost:8080/realms/home", Resource = "http://localhost:8383/mcp" }).Succeeded.Should().BeTrue("http is for a machine's own loopback");
    }

    [Theory]
    [InlineData("https://idp.example/realms/home", null)]
    [InlineData(null, "https://mnemarr.example/mcp")]
    public void should_refuse_half_of_it_and_say_that_both_are_needed(string? authority, string? resource)
    {
        var result = Validate(new McpOAuthOptions { Authority = authority, Resource = resource });

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("MNEMARR__MCP__OAUTH__AUTHORITY").And.Contain("MNEMARR__MCP__OAUTH__RESOURCE");
    }

    [Theory]
    [InlineData("http://idp.example/realms/home", "https://mnemarr.example/mcp", "AUTHORITY")]
    [InlineData("not an address", "https://mnemarr.example/mcp", "AUTHORITY")]
    [InlineData("https://idp.example/realms/home", "http://mnemarr.example/mcp", "RESOURCE")]
    [InlineData("https://idp.example/realms/home", "https://mnemarr.example/mcp?x=1", "RESOURCE")]
    [InlineData("https://idp.example/realms/home", "https://mnemarr.example/mcp#top", "RESOURCE")]
    public void should_refuse_an_address_that_is_not_safe_and_name_the_variable(string authority, string resource, string variable)
    {
        var result = Validate(new McpOAuthOptions { Authority = authority, Resource = resource });

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain($"MNEMARR__MCP__OAUTH__{variable}");
    }

    [Theory]
    [InlineData("")]
    [InlineData("two scopes")]
    [InlineData("quo\"te")]
    public void should_refuse_a_scope_that_is_not_one_name(string scope)
    {
        var result = Validate(new McpOAuthOptions { Authority = "https://idp.example/realms/home", Resource = "https://mnemarr.example/mcp", Scope = scope });

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("MNEMARR__MCP__OAUTH__SCOPE");
    }

    [Fact]
    public void should_trim_the_issuer_the_way_tokens_carry_it_and_be_off_without_both_values()
    {
        new McpOAuthOptions { Authority = " https://idp.example/realms/home/ ", Resource = "https://mnemarr.example/mcp" }.Issuer.Should().Be("https://idp.example/realms/home");
        new McpOAuthOptions { Authority = "https://idp.example/realms/home" }.IsEnabled.Should().BeFalse();
        new McpOAuthOptions().Scope.Should().Be("mnemarr-mcp");
    }
}
