using K7.Clients.Shared.Interfaces;

namespace K7.Clients.MAUI.Services;

public sealed class MauiExternalLinkService : IExternalLinkService
{
#if ANDROID
    // Android TV has no browser: a stub of the system takes https links and closes at once,
    // and it can win over the YouTube app, so a trailer link "opened" with nothing on screen.
    private const string TvBrowserStubPackage = "com.android.tv.frameworkpackagestubs";
#endif

    public Task<bool> OpenAsync(string url, CancellationToken cancellationToken = default)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https"))
            return Task.FromResult(false);

        return MainThread.InvokeOnMainThreadAsync(async () =>
        {
            try
            {
#if ANDROID
                if (TryOpenInApp(uri, out var opened))
                    return opened;
#endif
                return await Launcher.Default.OpenAsync(uri);
            }
            catch (Exception)
            {
                return false;
            }
        });
    }

#if ANDROID
    /// <summary>
    /// Sends the link to the app that owns it (YouTube for Android TV, SmartTube, the YouTube
    /// phone app) instead of the default handler. Returns false (nothing handled) when the link
    /// is just a web page, so the caller falls back to the launcher. <paramref name="opened"/>
    /// is false when only the TV browser stub could take the link.
    /// </summary>
    private static bool TryOpenInApp(Uri uri, out bool opened)
    {
        opened = false;
        var context = Platform.CurrentActivity ?? global::Android.App.Application.Context;
        var packageManager = context.PackageManager;
        if (packageManager is null)
            return false;

        var intent = CreateViewIntent(uri.AbsoluteUri);
        var handlers = QueryActivities(packageManager, intent);
        handlers.RemoveAll(h => h.PackageName == TvBrowserStubPackage);
        if (handlers.Count == 0)
            return true;

        // Apps that open any https page are browsers: the link is not theirs.
        var browsers = QueryActivities(packageManager, CreateViewIntent("https://example.com/"))
            .Select(h => h.PackageName)
            .ToHashSet(StringComparer.Ordinal);
        handlers.RemoveAll(h => browsers.Contains(h.PackageName));
        if (handlers.Count == 0)
            return false;

        // The default handler of the link when it is an app, else the first app by name. The
        // activity is started by name: SmartTube's YouTube filter has no DEFAULT category, so
        // an implicit start (even with a package) does not reach it.
        var preferred = ResolveDefaultPackage(packageManager, intent);
        var target = handlers.Exists(h => h.PackageName == preferred)
            ? handlers.Find(h => h.PackageName == preferred)
            : handlers.OrderBy(h => h.PackageName, StringComparer.Ordinal).First();
        intent.SetClassName(target.PackageName, target.ActivityName);
        intent.AddFlags(global::Android.Content.ActivityFlags.NewTask);
        context.StartActivity(intent);
        opened = true;
        return true;
    }

    private static global::Android.Content.Intent CreateViewIntent(string url)
    {
        var intent = new global::Android.Content.Intent(
            global::Android.Content.Intent.ActionView,
            global::Android.Net.Uri.Parse(url));
        intent.AddCategory(global::Android.Content.Intent.CategoryBrowsable);
        return intent;
    }

    // No MATCH_DEFAULT_ONLY: it drops activities whose filter has no DEFAULT category.
    private static List<(string PackageName, string ActivityName)> QueryActivities(
        global::Android.Content.PM.PackageManager packageManager,
        global::Android.Content.Intent intent)
    {
        var matches = OperatingSystem.IsAndroidVersionAtLeast(33)
            ? packageManager.QueryIntentActivities(
                intent,
                global::Android.Content.PM.PackageManager.ResolveInfoFlags.Of(0L))
            : QueryIntentActivitiesLegacy(packageManager, intent);
        var activities = new List<(string PackageName, string ActivityName)>();
        foreach (var match in matches)
        {
            if (match.ActivityInfo is { PackageName: { } package, Name: { } name })
                activities.Add((package, name));
        }

        return activities;
    }

    private static string? ResolveDefaultPackage(
        global::Android.Content.PM.PackageManager packageManager,
        global::Android.Content.Intent intent)
    {
        var match = OperatingSystem.IsAndroidVersionAtLeast(33)
            ? packageManager.ResolveActivity(
                intent,
                global::Android.Content.PM.PackageManager.ResolveInfoFlags.Of(
                    (long)global::Android.Content.PM.PackageInfoFlags.MatchDefaultOnly))
            : ResolveActivityLegacy(packageManager, intent);
        return match?.ActivityInfo?.PackageName;
    }

#pragma warning disable CA1422 // Pre-33 overloads, only called below API 33.
    private static IList<global::Android.Content.PM.ResolveInfo> QueryIntentActivitiesLegacy(
        global::Android.Content.PM.PackageManager packageManager,
        global::Android.Content.Intent intent) =>
        packageManager.QueryIntentActivities(intent, 0);

    private static global::Android.Content.PM.ResolveInfo? ResolveActivityLegacy(
        global::Android.Content.PM.PackageManager packageManager,
        global::Android.Content.Intent intent) =>
        packageManager.ResolveActivity(intent, global::Android.Content.PM.PackageInfoFlags.MatchDefaultOnly);
#pragma warning restore CA1422
#endif
}
