using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.AspNetCore.StaticFiles;

namespace Mnemarr.Host.Http;

public static class FrontendFiles
{
    private static readonly StaticFileOptions Caching = new() { OnPrepareResponse = Cache };

    /// <summary>
    /// The page that names the scripts is looked at again each time (a cheap check of its tag), so that a new version is shown at once and not hours later;
    /// the scripts and styles carry a hash in their name and never change under it, so they are kept for good.
    /// </summary>
    private static void Cache(StaticFileResponseContext context)
    {
        var headers = context.Context.Response.Headers;
        if (string.Equals(context.File.Name, "index.html", StringComparison.OrdinalIgnoreCase))
        {
            headers.CacheControl = "no-cache";
        }
        else if (context.Context.Request.Path.StartsWithSegments("/assets"))
        {
            headers.CacheControl = "public, max-age=31536000, immutable";
        }
        else
        {
            // The logo and the icon of the page keep their name from one version to the next: a day, so that they are not fetched again on every visit.
            headers.CacheControl = "public, max-age=86400";
        }
    }

    /// <summary>
    /// Compresses the scripts, the styles and the page of the application, and nothing else: they are the same for everybody and hold no secret, so
    /// compressing them over HTTPS opens no way to guess one (BREACH), while an answer of the API is never compressed here. A host behind a proxy that
    /// compresses already is not hurt: the proxy sees a compressed answer and leaves it.
    /// </summary>
    public static IServiceCollection AddMnemarrFrontendCompression(this IServiceCollection services) =>
        services.AddResponseCompression(options =>
        {
            options.EnableForHttps = true;
            options.MimeTypes = ["text/html", "text/css", "text/javascript", "application/javascript", "image/svg+xml"];
        });

    /// <summary>Serves the built frontend from <c>wwwroot</c>, next to the binary.</summary>
    public static WebApplication UseMnemarrFrontendFiles(this WebApplication app)
    {
        app.UseResponseCompression();
        app.UseDefaultFiles();
        app.UseStaticFiles(Caching);
        return app;
    }

    /// <summary>
    /// Any other path is a route of the single-page application. An unknown path under <c>/api</c> stays a 404:
    /// an API client must never receive the HTML shell.
    /// </summary>
    public static WebApplication MapMnemarrFrontendFallback(this WebApplication app)
    {
        app.MapFallback($"{ApiPaths.Prefix}/{{**path}}", () => Results.NotFound());
        app.MapFallbackToFile("index.html", Caching).AllowAnonymous();
        return app;
    }
}
