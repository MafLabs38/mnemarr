using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Mnemarr.Api.V1.Security;
using Mnemarr.Core.Accounts;
using Mnemarr.Core.Audit;
using Mnemarr.Core.Configuration;

namespace Mnemarr.Host.Security;

/// <summary>
/// OAuth on the MCP endpoint (ADR 0051), the recipe of Portarr's (its ADR 0028). Mnemarr is an OAuth protected resource (RFC 9728): it publishes which authorization server issues its tokens, announces that document in
/// the 401 of <c>/mcp</c>, and accepts there an access token from that server whose audience is this resource. The subject of the token must be linked to a person's account by an administrator; the call then runs as that
/// account, with its role as it is now, like a key of that account. The API keys and the session keep working: on <c>/mcp</c> a bearer that looks like a JWT goes to the token handler, a key to the key handler. Off until
/// <see cref="McpOAuthOptions"/> is set.
/// </summary>
public static class McpOAuth
{
    /// <summary>Validates the identity provider's access tokens (JWT bearer).</summary>
    public const string TokenScheme = "Mnemarr.McpOAuth";

    /// <summary>The scheme of <c>/mcp</c>: picks the token, the key or the session handler per request.</summary>
    public const string Scheme = "Mnemarr.Mcp";

    /// <summary>Answers the 401 of <c>/mcp</c>, with the metadata address when OAuth is on.</summary>
    public const string ChallengeScheme = "Mnemarr.McpChallenge";

    /// <summary>The policy of <c>/mcp</c>: signed in by one of the three ways, and not by a token whose subject is linked to nobody.</summary>
    public const string PolicyName = "mcp";

    /// <summary>The endpoint of the MCP.</summary>
    public const string McpPath = "/mcp";

    /// <summary>Where the protected resource metadata is served (RFC 9728 §3), followed by the resource's path.</summary>
    public const string MetadataPath = "/.well-known/oauth-protected-resource";

    /// <summary>The claim of the token's subject (OpenID Connect).</summary>
    public const string SubjectClaim = "sub";

    /// <summary>On the principal of a token whose subject is linked to no account: it is refused with a 403, and the administrator can see the subject to link.</summary>
    public const string UnlinkedClaim = "mnemarr:oauth-unlinked";

    public static IServiceCollection AddMnemarrMcpOAuth(this IServiceCollection services)
    {
        services.AddSingleton<UnlinkedIdentityLog>();
        services.AddSingleton<ProviderDownLog>();
        services.AddAuthentication()
            .AddJwtBearer(TokenScheme)
            .AddScheme<AuthenticationSchemeOptions, McpChallengeHandler>(ChallengeScheme, null)
            .AddPolicyScheme(Scheme, Scheme, options =>
            {
                options.ForwardChallenge = ChallengeScheme;
                options.ForwardForbid = ChallengeScheme;
            });

        // Read when a request comes, so every configuration source counts (the tests set it after registration).
        services.AddOptions<PolicySchemeOptions>(Scheme).Configure<IOptionsMonitor<McpOAuthOptions>>((options, oauth) =>
            options.ForwardDefaultSelector = context => SchemeOf(context.Request, oauth.CurrentValue.IsEnabled));

        services.AddOptions<JwtBearerOptions>(TokenScheme).Configure<IOptions<McpOAuthOptions>>((options, oauth) =>
        {
            var value = oauth.Value;
            if (!value.IsEnabled)
            {
                return;
            }

            options.Authority = value.Issuer;
            options.RequireHttpsMetadata = value.Issuer!.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
            options.MapInboundClaims = false;
            options.TokenValidationParameters.ValidIssuer = value.Issuer;
            options.TokenValidationParameters.ValidAudience = value.Resource!.Trim();
            options.TokenValidationParameters.NameClaimType = SubjectClaim;
            options.Events = new JwtBearerEvents { OnTokenValidated = OnTokenValidated, OnAuthenticationFailed = OnAuthenticationFailed };
        });

        services.AddAuthorizationBuilder().AddPolicy(PolicyName, policy => policy
            .AddAuthenticationSchemes(Scheme)
            .RequireAuthenticatedUser()
            .RequireAssertion(context => !context.User.HasClaim(claim => claim.Type == UnlinkedClaim)));
        return services;
    }

    /// <summary>The handler of a request to <c>/mcp</c>: the token's when OAuth is on and the request carries one, the key's, or the session's.</summary>
    private static string SchemeOf(HttpRequest request, bool oauthOn)
    {
        if (oauthOn && HasJwt(request))
        {
            return TokenScheme;
        }

        return ApiKeyHeader.Read(request) is null ? MnemarrSchemes.Cookie : ApiKeyHeader.Scheme;
    }

    /// <summary>Serves the protected resource metadata (RFC 9728) at the well-known address, bare and followed by the resource's path. Nothing is mapped while OAuth is off.</summary>
    public static void MapMnemarrMcpOAuthMetadata(this WebApplication app)
    {
        var oauth = app.Services.GetRequiredService<IOptions<McpOAuthOptions>>().Value;
        if (!oauth.IsEnabled)
        {
            return;
        }

        var metadata = Metadata(oauth);
        var paths = new[] { MetadataPath, MetadataPath + new Uri(oauth.Resource!.Trim()).AbsolutePath.TrimEnd('/') }.Distinct(StringComparer.Ordinal);
        foreach (var path in paths)
        {
            app.MapGet(path, () => Results.Json(metadata)).AllowAnonymous();
        }
    }

    /// <summary>The metadata document: this resource, its authorization server, the scope to ask for.</summary>
    public static ProtectedResourceMetadata Metadata(McpOAuthOptions oauth) => new(oauth.Resource!.Trim(), [oauth.Issuer!], [oauth.Scope], ["header"], "Mnemarr");

    /// <summary>The absolute address of the metadata, on the resource's own origin (never the Host a proxy rewrote).</summary>
    public static string MetadataUri(McpOAuthOptions oauth)
    {
        var resource = new Uri(oauth.Resource!.Trim());
        return resource.GetLeftPart(UriPartial.Authority) + MetadataPath + resource.AbsolutePath.TrimEnd('/');
    }

    /// <summary>A bearer in the Authorization header that has the three parts of a JWT (a key of Mnemarr never does) and that no key header accompanies.</summary>
    public static bool HasJwt(HttpRequest request)
    {
        if (!request.Path.StartsWithSegments(McpPath, StringComparison.OrdinalIgnoreCase) || !string.IsNullOrEmpty(request.Headers["X-Api-Key"].ToString()))
        {
            return false;
        }

        var authorization = request.Headers.Authorization.ToString();
        const string bearer = "Bearer ";
        if (!authorization.StartsWith(bearer, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var token = authorization[bearer.Length..].Trim();
        return token.StartsWith("eyJ", StringComparison.Ordinal) && token.Count(c => c == '.') == 2;
    }

    /// <summary>
    /// A token that fails because the identity provider could not be asked (a wrong authority, a provider that is down) is answered 401 like any other, and a client only shows "cannot connect": the log says why, since nothing
    /// else does. A token that is merely not valid (expired, another audience) is nobody's business and is not logged here.
    /// </summary>
    private static Task OnAuthenticationFailed(AuthenticationFailedContext context)
    {
        context.HttpContext.RequestServices.GetRequiredService<ProviderDownLog>().Record(context.Exception);
        return Task.CompletedTask;
    }

    /// <summary>Replaces the token's claims with the linked account's principal, or marks it unlinked (refused with a 403, and shown to the administrator).</summary>
    private static Task OnTokenValidated(TokenValidatedContext context)
    {
        var services = context.HttpContext.RequestServices;
        var subject = context.Principal?.FindFirstValue(SubjectClaim);
        if (string.IsNullOrEmpty(subject))
        {
            context.Fail("The token has no subject.");
            return Task.CompletedTask;
        }

        var issuer = services.GetRequiredService<IOptions<McpOAuthOptions>>().Value.Issuer!;
        if (services.GetRequiredService<AccountIdentityService>().Resolve(issuer, subject) is { } principal)
        {
            context.Principal = new ClaimsPrincipal(MnemarrClaims.Identity(principal, TokenScheme, new Claim(MnemarrClaims.Via, "oauth")));
            return Task.CompletedTask;
        }

        var name = context.Principal?.FindFirstValue("preferred_username") ?? context.Principal?.FindFirstValue("email");
        services.GetRequiredService<UnlinkedIdentityLog>().Record(subject, name);
        context.Principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(UnlinkedClaim, bool.TrueString), new Claim(SubjectClaim, subject)], TokenScheme));
        return Task.CompletedTask;
    }
}

/// <summary>The protected resource metadata (RFC 9728 §2), with the fields a client needs.</summary>
public sealed record ProtectedResourceMetadata(
    [property: JsonPropertyName("resource")] string Resource,
    [property: JsonPropertyName("authorization_servers")] IReadOnlyList<string> AuthorizationServers,
    [property: JsonPropertyName("scopes_supported")] IReadOnlyList<string> ScopesSupported,
    [property: JsonPropertyName("bearer_methods_supported")] IReadOnlyList<string> BearerMethodsSupported,
    [property: JsonPropertyName("resource_name")] string ResourceName);

/// <summary>
/// The 401 and 403 of <c>/mcp</c>. With OAuth on, the 401 says where the metadata is and which scope to ask for (RFC 9728 §5.1), which is how a client such as claude.ai learns how to sign in; otherwise it asks for a
/// key as before.
/// </summary>
public sealed class McpChallengeHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    private readonly IOptionsMonitor<McpOAuthOptions> _oauth;

    public McpChallengeHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder, IOptionsMonitor<McpOAuthOptions> oauth)
        : base(options, logger, encoder)
    {
        _oauth = oauth;
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(AuthenticateResult.NoResult());

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        var oauth = _oauth.CurrentValue;
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.Headers.WWWAuthenticate = oauth.IsEnabled
            ? $"Bearer realm=\"mnemarr\", resource_metadata=\"{McpOAuth.MetadataUri(oauth)}\", scope=\"{oauth.Scope}\""
            : "Bearer realm=\"mnemarr\"";
        return Task.CompletedTask;
    }

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    }
}

/// <summary>
/// Writes a valid token whose subject no account is linked to into the audit log, once per subject and per ten minutes (a client retries): the line gives the administrator the subject to link (the Accounts page).
/// </summary>
public sealed class UnlinkedIdentityLog
{
    private static readonly TimeSpan Quiet = TimeSpan.FromMinutes(10);

    private readonly IAuditLog _audit;
    private readonly TimeProvider _clock;
    private readonly ILogger<UnlinkedIdentityLog> _logger;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, DateTimeOffset> _seen = new(StringComparer.Ordinal);

    public UnlinkedIdentityLog(IAuditLog audit, TimeProvider clock, ILogger<UnlinkedIdentityLog> logger)
    {
        _audit = audit;
        _clock = clock;
        _logger = logger;
    }

    public void Record(string subject, string? name)
    {
        var now = _clock.GetUtcNow();
        var first = false;
        // Decided in one step, so that two retries of the same subject at once write one line.
        _seen.AddOrUpdate(
            subject,
            _ =>
            {
                first = true;
                return now;
            },
            (_, last) =>
            {
                first = now - last >= Quiet;
                return first ? now : last;
            });
        if (!first)
        {
            return;
        }

        _logger.LogWarning("An OAuth token for {Subject} reached /mcp, but no enabled account is linked to it: link it on the Accounts page", subject);
        _audit.Append(AuditActors.Unknown, "mcp.oauth-unlinked", name ?? "-", $"subject {subject}: no enabled account is linked to this identity");
    }
}

/// <summary>
/// Says in the log, at most once a minute, that the identity provider could not be asked: a client that retries does not fill it, and the administrator reads the reason that a client does not show. A token that is merely not
/// valid (expired, another audience) is nobody's business and is not logged.
/// </summary>
public sealed class ProviderDownLog
{
    private static readonly TimeSpan Quiet = TimeSpan.FromMinutes(1);

    private readonly TimeProvider _clock;
    private readonly ILogger<ProviderDownLog> _logger;
    private long _last = long.MinValue;

    public ProviderDownLog(TimeProvider clock, ILogger<ProviderDownLog> logger)
    {
        _clock = clock;
        _logger = logger;
    }

    public void Record(Exception failure)
    {
        // IDX20803 and IDX20804: the configuration of the provider could not be retrieved.
        if (!failure.Message.Contains("IDX20803", StringComparison.Ordinal) && !failure.Message.Contains("IDX20804", StringComparison.Ordinal))
        {
            return;
        }

        var now = _clock.GetTimestamp();
        var last = Interlocked.Read(ref _last);
        if ((last == long.MinValue || _clock.GetElapsedTime(last, now) >= Quiet) && Interlocked.CompareExchange(ref _last, now, last) == last)
        {
            _logger.LogWarning("The configuration of the identity provider could not be fetched ({Type}): every token of /mcp is refused until MNEMARR__MCP__OAUTH__AUTHORITY is right and the provider answers", failure.GetType().Name);
        }
    }
}
