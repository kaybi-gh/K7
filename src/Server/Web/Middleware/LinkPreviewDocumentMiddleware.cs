using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Settings;
using K7.Server.Application.Features.LinkPreview.Queries.GetLinkPreview;
using K7.Shared.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Endpoints;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Localization;
using AppComponent = K7.Server.Web.Components.App;

namespace K7.Server.Web.Middleware;

public sealed class LinkPreviewDocumentMiddleware(
    RequestDelegate next,
    IConfiguration configuration,
    IStringLocalizer<AppComponent> localizer,
    ILogger<LinkPreviewDocumentMiddleware> logger)
{
    internal const string CacheControl = "no-store";

    public async Task InvokeAsync(
        HttpContext context,
        ISender sender,
        IServerSettingsService serverSettings,
        IMemoryCache memoryCache)
    {
        if (!ShouldHandle(context))
        {
            await next(context);
            return;
        }

        var path = context.Request.Path.Value ?? "/";
        LinkPreview? preview = null;
        if (ShouldIncludeMediaPreview(path, await GetMediaLinkPreviewsEnabledAsync(serverSettings, memoryCache, context.RequestAborted)))
        {
            try
            {
                preview = await sender.Send(new GetLinkPreviewQuery(path), context.RequestAborted);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Link preview lookup failed for {Path}", path);
            }
        }

        var origin = LinkPreviewUrls.Origin(
            context.Request,
            configuration["BaseUrl"]?.TrimEnd('/') ?? "https://localhost:7443");
        var serverName = configuration["Server:Name"] is { Length: > 0 } name ? name : "K7";
        var html = LinkPreviewDocument.Render(
            origin,
            context.Request.Path,
            serverName,
            localizer["Description"],
            LinkPreviewUrls.ImageAsset,
            preview,
            preview?.GenericType is { } type ? localizer[$"MediaType_{type}"].Value : null);

        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = "text/html; charset=utf-8";
        // Never cacheable: the same URL serves the app shell once the browser has a session
        // cookie. A cached copy of this document (browser or reverse proxy) kept redirecting
        // signed-in phones to /welcome, which sent them back to / in a tight loop.
        context.Response.Headers.CacheControl = CacheControl;
        await context.Response.WriteAsync(html, context.RequestAborted);
    }

    internal static bool ShouldHandle(HttpContext context) =>
        HttpMethods.IsGet(context.Request.Method)
        && context.User.Identity?.IsAuthenticated != true
        && (IsPreviewPath(context.Request.Path) || IsSignedInPage(context.GetEndpoint()));

    /// <summary>
    /// Any other page of the app that needs an account (Discover, a playlist, a person). A link
    /// to it previews as the server itself, with nothing about what it shows, instead of
    /// following the redirection to the sign-in page.
    /// </summary>
    internal static bool IsSignedInPage(Endpoint? endpoint) =>
        endpoint?.Metadata.GetMetadata<ComponentTypeMetadata>() is not null
        && endpoint.Metadata.GetMetadata<IAuthorizeData>() is not null
        && endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null;

    internal static bool ShouldIncludeMediaPreview(string path, bool mediaLinkPreviewsEnabled) =>
        mediaLinkPreviewsEnabled && LinkPreviewRoute.TryParse(path, out _);

    internal static bool IsPreviewPath(PathString path)
    {
        var value = path.Value ?? "/";
        if (value == "/" || value.Length == 0)
            return true;

        // A share page is public: its visitor gets the app itself, which carries the preview
        // tags (see App.razor). This document would send it to the sign-in page.
        return LinkPreviewRoute.TryParse(value, out var target)
            && target.Kind is not (LinkPreviewKind.Share or LinkPreviewKind.Retrospective);
    }

    private static async Task<bool> GetMediaLinkPreviewsEnabledAsync(
        IServerSettingsService serverSettings,
        IMemoryCache memoryCache,
        CancellationToken cancellationToken)
    {
        var flags = await memoryCache.GetOrCreateAsync(ServerFeatureFlagsCache.Key, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = ServerFeatureFlagsCache.Duration;
            return await serverSettings.GetFeatureFlagsAsync(cancellationToken);
        }) ?? new ServerFeatureFlagsDto();

        return flags.MediaLinkPreviewsEnabled;
    }
}

public static class LinkPreviewDocumentMiddlewareExtensions
{
    public static IApplicationBuilder UseLinkPreviewDocuments(this IApplicationBuilder app) =>
        app.UseMiddleware<LinkPreviewDocumentMiddleware>();
}
