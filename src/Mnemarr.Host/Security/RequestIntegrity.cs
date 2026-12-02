using Microsoft.AspNetCore.Mvc;
using Mnemarr.Host.Http;
namespace Mnemarr.Host.Security;

/// <summary>
/// The protection against cross-site requests (ADR 0016), on top of <c>SameSite=Strict</c>: a write to the API that does not carry an API key
/// must carry the custom header that only the interface, and a tool that means to, sends. A browser cannot add it to a form or a link. The endpoint of the MCP is held to it only when the request carries a cookie: a
/// request with no cookie has no session of a person to ride on, and a client that signs in with OAuth (ADR 0051) has to be told how to, with a 401, before it has sent a header of ours.
/// </summary>
public sealed class RequestIntegrityMiddleware
{
    public const string HeaderName = "X-Mnemarr-Request";
    private static readonly HashSet<string> SafeMethods = new(StringComparer.OrdinalIgnoreCase) { "GET", "HEAD", "OPTIONS" };
    private readonly RequestDelegate _next;

    public RequestIntegrityMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public Task InvokeAsync(HttpContext context)
    {
        var isWrite = !SafeMethods.Contains(context.Request.Method);
        var isApi = ApiPaths.IsApi(context.Request.Path);
        if (isWrite && isApi && ApiKeyHeader.Read(context.Request) is null && !McpOAuth.HasJwt(context.Request) && !context.Request.Headers.ContainsKey(HeaderName) && !CarriesNoCookieToMcp(context.Request))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return context.Response.WriteAsJsonAsync(
                new ProblemDetails { Status = StatusCodes.Status403Forbidden, Title = $"A write needs the {HeaderName} header." },
                options: null,
                contentType: "application/problem+json",
                cancellationToken: context.RequestAborted);
        }

        return _next(context);
    }

    /// <summary>A call to the MCP endpoint that carries no cookie: there is nothing of a person's in it for a cross-site request to use.</summary>
    private static bool CarriesNoCookieToMcp(HttpRequest request) =>
        request.Path.StartsWithSegments(McpOAuth.McpPath, StringComparison.OrdinalIgnoreCase) && !request.Headers.ContainsKey("Cookie");
}
