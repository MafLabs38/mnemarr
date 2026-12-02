using Microsoft.Extensions.Options;

namespace Mnemarr.Core.Configuration;

/// <summary>
/// OAuth on the MCP endpoint (ADR 0051), section <c>Mcp:OAuth</c>: <c>MNEMARR__MCP__OAUTH__AUTHORITY</c>, <c>MNEMARR__MCP__OAUTH__RESOURCE</c>, <c>MNEMARR__MCP__OAUTH__SCOPE</c>. Off until both the authority and the
/// resource are set. Mnemarr is then an OAuth protected resource (RFC 9728): it publishes where to get a token, accepts on <c>/mcp</c> an access token that identity provider issued for this resource, and acts as the
/// account that the administrator linked to the token's subject. The API keys keep working next to it.
/// </summary>
public sealed class McpOAuthOptions
{
    public const string SectionName = "Mcp:OAuth";

    /// <summary>The scope a client asks for when nothing else is configured.</summary>
    public const string DefaultScope = "mnemarr-mcp";

    /// <summary>The issuer of the tokens, e.g. a Keycloak realm (<c>https://sso.example.com/realms/home</c>).</summary>
    public string? Authority { get; set; }

    /// <summary>The public address of the MCP endpoint as clients type it (<c>https://mnemarr.example.com/mcp</c>): the <c>resource</c> of the metadata, and the audience a token must carry.</summary>
    public string? Resource { get; set; }

    /// <summary>The scope clients ask for, the one the identity provider maps to this resource's audience.</summary>
    public string Scope { get; set; } = DefaultScope;

    public bool IsEnabled => !string.IsNullOrWhiteSpace(Authority) && !string.IsNullOrWhiteSpace(Resource);

    /// <summary>The issuer as tokens carry it (no trailing slash), or null when off.</summary>
    public string? Issuer => IsEnabled ? Authority!.Trim().TrimEnd('/') : null;
}

/// <summary>Fails startup on a half-set or unsafe OAuth configuration rather than refusing every token later.</summary>
public sealed class McpOAuthOptionsValidator : IValidateOptions<McpOAuthOptions>
{
    public ValidateOptionsResult Validate(string? name, McpOAuthOptions options)
    {
        var authority = string.IsNullOrWhiteSpace(options.Authority) ? null : options.Authority.Trim();
        var resource = string.IsNullOrWhiteSpace(options.Resource) ? null : options.Resource.Trim();
        if (authority is null && resource is null)
        {
            return ValidateOptionsResult.Success;
        }

        var failures = new List<string>();
        if (authority is null || resource is null)
        {
            failures.Add("Mcp:OAuth needs both MNEMARR__MCP__OAUTH__AUTHORITY and MNEMARR__MCP__OAUTH__RESOURCE, or neither.");
        }

        if (authority is not null && !IsSafeUri(authority))
        {
            failures.Add("MNEMARR__MCP__OAUTH__AUTHORITY must be an absolute https address (http only on localhost).");
        }

        if (resource is not null && !IsEndpointUri(resource))
        {
            failures.Add("MNEMARR__MCP__OAUTH__RESOURCE must be the absolute https address of the MCP endpoint (e.g. https://mnemarr.example.com/mcp), without query or fragment.");
        }

        if (string.IsNullOrWhiteSpace(options.Scope) || options.Scope.Any(c => char.IsWhiteSpace(c) || c is '"' or '\\'))
        {
            failures.Add("MNEMARR__MCP__OAUTH__SCOPE must be one scope name, without spaces or quotes.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static bool IsSafeUri(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))
        && string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment);

    private static bool IsEndpointUri(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))
        && string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment);
}
