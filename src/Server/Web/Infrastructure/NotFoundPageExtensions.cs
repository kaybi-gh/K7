using Microsoft.AspNetCore.Diagnostics;

namespace K7.Server.Web.Infrastructure;

/// <summary>
/// An address no endpoint knows, opened in a browser, gets the "page not found" page of the app
/// instead of an empty answer. Everything that is not a page (API, streams, assets, sign-in
/// protocol) keeps its bare 404.
/// </summary>
public static class NotFoundPageExtensions
{
    internal const string PagePath = "/not-found";

    private static readonly string[] _notPages =
        ["/api", "/rest", "/hub", "/connect", "/openapi", "/scalar", "/_framework", "/_content", "/_blazor"];

    public static IApplicationBuilder UseNotFoundPage(this IApplicationBuilder app)
    {
        // Not in a UseWhen branch: a branch loses the routes of the app, and the page would not be found either.
        app.UseStatusCodePagesWithReExecute(PagePath, createScopeForStatusCodePages: true);
        return app.Use(async (context, next) =>
        {
            var isPage = IsPageRequest(context);
            await next(context);

            // Only a missing page: the other empty errors mean something to whoever sent the request.
            if ((!isPage || context.Response.StatusCode != StatusCodes.Status404NotFound)
                && context.Features.Get<IStatusCodePagesFeature>() is { } statusCodePages)
                statusCodePages.Enabled = false;
        });
    }

    internal static bool IsPageRequest(HttpContext context) =>
        HttpMethods.IsGet(context.Request.Method)
        && context.Request.Headers.Accept.ToString().Contains("text/html", StringComparison.OrdinalIgnoreCase)
        && !_notPages.Any(prefix => context.Request.Path.StartsWithSegments(prefix));
}
