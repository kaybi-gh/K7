#:sdk Microsoft.NET.Sdk.Web
#:package Markdig@0.41.3
#:property PublishAot=false
#:property JsonSerializerIsReflectionEnabledByDefault=true

// Builds the K7 website (landing page and documentation) into site/dist.
// Run it with: dotnet run site/build.cs
// To see it on http://localhost:4177, built again at each change: dotnet run site/build.cs -- --serve

using System.Net;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Markdig;
using Markdig.Extensions.AutoIdentifiers;
using Markdig.Extensions.CustomContainers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Microsoft.Extensions.FileProviders;

const string Repository = "https://github.com/kaybi-gh/K7";
const string Address = "https://about.k7.kaybi.dev/";

// The documentation: one space per reader, each with its own menu. A page of docs/pages has its French text
// beside it (request.md, request.fr.md). The other guides are in English only.
// Names are written [[francais||english]], like in the templates.
(string Slug, string Name, string Text, (string Source, string Slug, string Name)[] Pages)[] spaces =
[
    ("use", "[[Utiliser||Use]]", "[[Regarder, écouter, demander un titre. Pour tous ceux qui ont un compte.||Watch, listen, request a title. For everyone with an account.]]",
    [
        ("docs/pages/use/first-steps.md", "first-steps", "[[Premiers pas||First steps]]"),
        ("docs/pages/use/install-apps.md", "install-apps", "[[Installer l'application||Install the app]]"),
        ("docs/pages/use/account.md", "account", "[[Votre compte||Your account]]"),
        ("docs/pages/use/browse.md", "browse", "[[Trouver quoi regarder||Find something to play]]"),
        ("docs/pages/use/video-player.md", "video-player", "[[Regarder une vidéo||Watch a video]]"),
        ("docs/pages/use/music.md", "listen", "[[Écouter de la musique||Listen to music]]"),
        ("docs/pages/use/playlists.md", "playlists", "[[Playlists et collections||Playlists and collections]]"),
        ("docs/pages/use/my-activity.md", "my-activity", "[[Noter et retrouver||Rate and look back]]"),
        ("docs/pages/use/request.md", "request", "[[Demander un titre||Request a title]]"),
        ("docs/pages/use/offline.md", "offline", "[[Regarder hors ligne||Watch offline]]"),
        ("docs/pages/use/cast.md", "cast", "[[Lire sur un autre appareil||Play on another device]]"),
        ("docs/pages/use/external-apps.md", "external-apps", "[[Applications de musique||Other music apps]]"),
        ("docs/pages/use/watch-together.md", "watch-together", "[[Regarder ensemble||Watch together]]"),
        ("docs/pages/use/share-link.md", "share-link", "[[Partager par lien||Share by link]]"),
        ("docs/pages/use/privacy.md", "privacy", "[[Choisir ce que vous partagez||Choose what you share]]"),
        ("docs/pages/use/appearance.md", "appearance", "[[Mettre K7 à votre goût||Make K7 yours]]"),
        ("docs/pages/use/scrobbling.md", "scrobbling", "[[Relier Last.fm et Trakt||Link Last.fm and Trakt]]"),
        ("docs/pages/use/report-problem.md", "report-problem", "[[Signaler un problème||Report a problem]]"),
        ("docs/pages/use/help.md", "help", "[[Questions fréquentes||Common questions]]")
    ]),
    ("admin", "[[Administrer||Administer]]", "[[Installer K7, ajouter des bibliothèques, régler et dépanner le serveur.||Install K7, add libraries, set up and repair the server.]]",
    [
        ("docs/pages/admin/quick-start.md", "quick-start", "[[Installer K7||Install K7]]"),
        ("docs/pages/admin/platforms.md", "platforms", "[[Unraid et Kubernetes||Unraid and Kubernetes]]"),
        ("docs/pages/admin/reverse-proxy.md", "reverse-proxy", "[[Ouvrir sur internet||Open to the internet]]"),
        ("docs/pages/admin/transcoding.md", "transcoding", "[[Transcodage matériel||Hardware transcoding]]"),
        ("docs/pages/admin/import.md", "import", "[[Importer d'un autre serveur||Import from another server]]"),
        ("docs/pages/admin/libraries.md", "libraries", "[[Ajouter vos médias||Add your media]]"),
        ("docs/pages/admin/scan.md", "scan", "[[Comprendre un scan||Understand a scan]]"),
        ("docs/pages/admin/fix-titles.md", "fix-titles", "[[Corriger un titre||Correct a title]]"),
        ("docs/pages/admin/accounts.md", "accounts", "[[Créer des comptes||Create accounts]]"),
        ("docs/pages/admin/oidc.md", "oidc", "[[Connexion externe||External sign-in]]"),
        ("docs/pages/admin/children.md", "children", "[[Protéger un enfant||Protect a child]]"),
        ("docs/pages/admin/defaults.md", "defaults", "[[Expérience par défaut||Default experience]]"),
        ("docs/pages/admin/requests-setup.md", "requests-setup", "[[Ouvrir les demandes||Turn on requests]]"),
        ("docs/pages/admin/public-sharing.md", "public-sharing", "[[Liens publics||Public links]]"),
        ("docs/pages/admin/federation-setup.md", "federation-setup", "[[Relier deux serveurs||Link two servers]]"),
        ("docs/pages/admin/integrations.md", "integrations", "[[Connecter des services||Connect services]]"),
        ("docs/pages/admin/notifications.md", "notifications", "Notifications"),
        ("docs/pages/admin/activity.md", "activity", "[[Voir qui regarde||See who is watching]]"),
        ("docs/pages/admin/maintenance.md", "maintenance", "[[Entretien et mémoire||Upkeep and memory]]"),
        ("docs/pages/admin/backup.md", "backup", "[[Sauvegarder||Back up]]"),
        ("docs/pages/admin/upgrade.md", "upgrade", "[[Mettre à jour||Update]]"),
        ("docs/pages/admin/troubleshooting.md", "troubleshooting", "[[Résoudre un problème||Fix a problem]]"),
        ("docs/pages/admin/configuration.md", "configuration", "[[Référence||Reference]]")
    ]),
    // For developers, in English whatever the language of the site: the guides, their menu and their index.
    ("develop", "[[Développer||Develop]]", "[[Le code de K7, son architecture et la façon d'y contribuer.||The code of K7, its architecture and how to contribute.]]",
    [
        ("CONTRIBUTING.md", "contributing", "Contributing"),
        ("docs/dev/developing.md", "developing", "Developing"),
        ("docs/dev/clients.md", "clients", "Clients"),
        ("docs/dev/releasing.md", "releasing", "Releasing"),
        ("docs/dev/architecture.md", "architecture", "Architecture"),
        ("docs/dev/ui-layout.md", "ui-layout", "Client code layout"),
        ("docs/dev/design.md", "design", "Design"),
        ("docs/dev/inherited-settings.md", "inherited-settings", "Inherited settings"),
        ("docs/dev/background-tasks.md", "background-tasks", "Background tasks"),
        ("docs/dev/server-behavior.md", "server-behavior", "Server behavior"),
        ("docs/dev/library-processing.md", "library-processing", "Library processing"),
        ("docs/dev/music-identification.md", "music-identification", "Music album identification"),
        ("docs/dev/video-playback.md", "video-playback", "Video playback"),
        ("docs/dev/desktop-video.md", "desktop-video", "Desktop video"),
        ("docs/dev/picture-in-picture.md", "picture-in-picture", "Picture in picture"),
        ("docs/dev/playback-bookmarks.md", "playback-bookmarks", "Playback bookmarks"),
        ("docs/dev/transcoding.md", "transcoding-internals", "Transcoding"),
        ("docs/dev/hls-timestamps.md", "hls-timestamps", "HLS timestamps"),
        ("docs/dev/music-playback.md", "music-playback", "Music playback"),
        ("docs/dev/offline-downloads.md", "offline-downloads", "Offline downloads"),
        ("docs/dev/discovery.md", "discovery", "Discovery"),
        ("docs/dev/discovery-client.md", "discovery-client", "Discovery client"),
        ("docs/dev/media-requests.md", "media-requests", "Media requests"),
        ("docs/dev/wishes-and-reports.md", "wishes-and-reports", "Wishes and reports"),
        ("docs/dev/recommendations.md", "recommendations", "Recommendations"),
        ("docs/dev/retrospective.md", "retrospective", "Retrospective"),
        ("docs/dev/accounts.md", "accounts-internals", "Accounts and profiles"),
        ("docs/dev/native-sign-in.md", "native-sign-in", "Native sign-in"),
        ("docs/dev/federation.md", "federation-internals", "Federation"),
        ("docs/dev/public-shares.md", "public-shares", "Public shares"),
        ("docs/dev/integrations.md", "integrations-internals", "Integrations"),
        ("docs/dev/opensubsonic.md", "opensubsonic", "OpenSubsonic")
    ]),
    // What K7 does, in detail. The other spaces say how to use it, set it up or change its code: see related.
    ("features", "[[Fonctionnalités||Features]]", "[[Ce que fait K7, en détail : chaque fonction, ses règles et ses limites.||What K7 does, in detail: every feature, its rules and its limits.]]",
    [
        ("docs/pages/features/concepts.md", "concepts", "Concepts"),
        ("docs/pages/features/apps.md", "apps", "[[Applications et appareils||Apps and devices]]"),
        ("docs/pages/features/keyboard.md", "keyboard", "[[Clavier et télécommande||Keyboard and remote]]"),
        ("docs/pages/features/live-sync.md", "live-sync", "[[Synchronisation entre appareils||Sync between devices]]"),
        ("docs/pages/features/customization.md", "customization", "[[Thèmes et mise en page||Themes and layout]]"),
        ("docs/pages/features/catalog.md", "catalog", "[[Catalogue et recherche||Catalogue and search]]"),
        ("docs/pages/features/identification.md", "identification", "[[Identification des médias||Media identification]]"),
        ("docs/pages/features/metadata.md", "metadata", "[[Affiches et informations||Posters and information]]"),
        ("docs/pages/features/linked-movies.md", "linked-movies", "[[Films liés à une série||Movies linked to a series]]"),
        ("docs/pages/features/lists.md", "lists", "[[Playlists et collections||Playlists and collections]]"),
        ("docs/pages/features/library-management.md", "library-management", "[[Bibliothèques||Libraries]]"),
        ("docs/pages/features/playback.md", "playback", "[[Lecture vidéo||Video playback]]"),
        ("docs/pages/features/music.md", "music", "[[Musique||Music]]"),
        ("docs/pages/features/downloads.md", "downloads", "[[Téléchargements||Downloads]]"),
        ("docs/pages/features/remote-control.md", "remote-control", "[[Contrôle à distance et Chromecast||Remote control and Chromecast]]"),
        ("docs/pages/features/synced-playback.md", "synced-playback", "[[Lecture synchronisée||Synced playback]]"),
        ("docs/pages/features/conversion.md", "conversion", "[[Transcodage||Transcoding]]"),
        ("docs/pages/features/recommendations.md", "suggestions", "[[Goûts et suggestions||Tastes and suggestions]]"),
        ("docs/pages/features/discover.md", "discover", "[[Découverte et envies||Discover and wishes]]"),
        ("docs/pages/features/requests.md", "requests", "[[Demandes et suivis||Requests and follows]]"),
        ("docs/pages/features/history.md", "history", "[[Historique et statistiques||History and statistics]]"),
        ("docs/pages/features/retrospective.md", "yearly-review", "[[Rétrospective||Retrospective]]"),
        ("docs/pages/features/scrobble.md", "scrobble", "Scrobbling"),
        ("docs/pages/features/social.md", "social", "[[Social et confidentialité||Social and privacy]]"),
        ("docs/pages/features/shared-profiles.md", "shared-profiles", "[[Profils partagés||Shared profiles]]"),
        ("docs/pages/features/public-links.md", "public-links", "[[Liens publics||Public links]]"),
        ("docs/pages/features/federation.md", "federation", "[[Serveurs liés||Linked servers]]"),
        ("docs/pages/features/sign-in.md", "sign-in", "[[Comptes et connexion||Accounts and sign-in]]"),
        ("docs/pages/features/restrictions.md", "restrictions", "[[Contrôle parental||Parental controls]]"),
        ("docs/pages/features/server-defaults.md", "server-defaults", "[[Expérience par défaut||Default experience]]"),
        ("docs/pages/features/connections.md", "connections", "[[Services connectés||Connected services]]"),
        ("docs/pages/features/migration.md", "migration", "[[Importer||Import]]"),
        ("docs/pages/features/alerts.md", "alerts", "Notifications"),
        ("docs/pages/features/problem-reports.md", "problem-reports", "[[Signalements||Problem reports]]"),
        ("docs/pages/features/monitoring.md", "monitoring", "[[Santé du serveur||Server health]]")
    ])
];

// The titles inside the menus, each above the page it starts at.
var groups = new Dictionary<string, string>
{
    ["browse"] = "[[Regarder et écouter||Watch and listen]]",
    ["privacy"] = "[[Vos réglages||Your settings]]",
    ["report-problem"] = "[[Aide||Help]]",
    ["libraries"] = "[[Médias et comptes||Media and accounts]]",
    ["defaults"] = "[[Ouvrir des fonctions||Turn features on]]",
    ["activity"] = "[[Entretenir||Keep it running]]",
    ["apps"] = "Interface",
    ["catalog"] = "[[Médias||Media]]",
    ["playback"] = "[[Lecture||Playback]]",
    ["suggestions"] = "[[Suggestions et demandes||Suggestions and requests]]",
    ["history"] = "[[Activité||Activity]]",
    ["social"] = "[[Partage||Sharing]]",
    ["sign-in"] = "[[Comptes||Accounts]]",
    ["server-defaults"] = "[[Administration||Administration]]",
    ["architecture"] = "Architecture and patterns",
    ["library-processing"] = "Library",
    ["video-playback"] = "Playback",
    ["discovery"] = "Suggestions and requests",
    ["accounts-internals"] = "Accounts and sharing",
    ["integrations-internals"] = "Other services"
};

// The guides of a feature. A feature leads to them from its top, and they lead back to it from their foot.
var related = new Dictionary<string, string[]>
{
    ["concepts"] = [], // Its text leads to the features.
    ["linked-movies"] = ["browse", "requests-setup", "library-processing", "media-requests"],
    ["apps"] = ["install-apps", "first-steps", "clients", "desktop-video"],
    ["keyboard"] = ["browse", "video-player", "listen", "ui-layout"],
    ["live-sync"] = ["appearance", "video-player", "cast", "architecture"],
    ["catalog"] = ["browse", "libraries"],
    ["customization"] = ["appearance", "defaults", "design", "inherited-settings"],
    ["playback"] = ["video-player", "transcoding", "video-playback", "desktop-video", "playback-bookmarks"],
    ["conversion"] = ["transcoding", "activity", "transcoding-internals", "hls-timestamps"],
    ["music"] = ["listen", "external-apps", "integrations", "music-playback", "music-identification"],
    ["downloads"] = ["offline", "offline-downloads"],
    ["remote-control"] = ["cast", "video-playback"],
    ["synced-playback"] = ["watch-together", "architecture"],
    ["metadata"] = ["fix-titles", "libraries", "library-processing"],
    ["identification"] = ["libraries", "fix-titles", "library-processing", "music-identification"],
    ["suggestions"] = ["my-activity", "recommendations"],
    ["discover"] = ["request", "requests-setup", "discovery", "discovery-client"],
    ["requests"] = ["request", "requests-setup", "media-requests"],
    ["lists"] = ["playlists"],
    ["history"] = ["my-activity", "activity", "playback-bookmarks"],
    ["yearly-review"] = ["my-activity", "public-sharing", "retrospective"],
    ["scrobble"] = ["scrobbling", "integrations", "integrations-internals"],
    ["social"] = ["privacy", "federation-internals"],
    ["shared-profiles"] = ["watch-together", "accounts-internals"],
    ["public-links"] = ["share-link", "public-sharing", "public-shares"],
    ["federation"] = ["privacy", "federation-setup", "federation-internals"],
    ["sign-in"] = ["first-steps", "account", "accounts", "oidc", "accounts-internals", "native-sign-in"],
    ["restrictions"] = ["children", "accounts", "accounts-internals"],
    ["library-management"] = ["libraries", "scan", "fix-titles", "library-processing", "background-tasks"],
    ["server-defaults"] = ["defaults", "inherited-settings"],
    ["connections"] = ["external-apps", "scrobbling", "integrations", "requests-setup", "integrations-internals", "opensubsonic"],
    ["migration"] = ["import"],
    ["alerts"] = ["notifications", "integrations-internals"],
    ["problem-reports"] = ["report-problem", "requests-setup", "wishes-and-reports"],
    ["monitoring"] = ["maintenance", "scan", "activity", "backup", "background-tasks", "server-behavior"]
};

// The icon of each page, from site/src/icons.svg.
var icons = new Dictionary<string, string>
{
    ["first-steps"] = "hand-waving", ["install-apps"] = "devices", ["account"] = "user-circle", ["browse"] = "magnifying-glass",
    ["video-player"] = "play-circle", ["listen"] = "headphones", ["playlists"] = "playlist", ["my-activity"] = "star",
    ["request"] = "paper-plane-tilt", ["offline"] = "download-simple", ["cast"] = "screencast", ["watch-together"] = "users-three",
    ["share-link"] = "share-network", ["privacy"] = "lock-simple", ["appearance"] = "palette", ["external-apps"] = "vinyl-record",
    ["scrobbling"] = "lastfm-logo", ["report-problem"] = "flag", ["help"] = "question", ["feedback"] = "chat-circle-text", ["brand"] = "palette",
    ["quick-start"] = "rocket-launch", ["platforms"] = "cube", ["reverse-proxy"] = "globe", ["import"] = "arrow-square-in",
    ["libraries"] = "books", ["fix-titles"] = "pencil-simple", ["accounts"] = "user-plus", ["oidc"] = "key",
    ["children"] = "shield-check", ["defaults"] = "sliders-horizontal", ["requests-setup"] = "tray", ["public-sharing"] = "link-simple",
    ["federation-setup"] = "plugs-connected", ["integrations"] = "puzzle-piece", ["notifications"] = "bell", ["transcoding"] = "graphics-card",
    ["activity"] = "pulse", ["maintenance"] = "broom", ["scan"] = "list-dashes", ["backup"] = "floppy-disk", ["upgrade"] = "arrow-circle-up",
    ["troubleshooting"] = "wrench", ["configuration"] = "list-dashes",
    ["keyboard"] = "keyboard", ["live-sync"] = "arrows-clockwise",
    ["apps"] = "devices", ["playback"] = "film-slate", ["music"] = "music-notes", ["metadata"] = "image",
    ["suggestions"] = "sparkle", ["discover"] = "compass", ["requests"] = "paper-plane-tilt", ["social"] = "chat-circle-text",
    ["shared-profiles"] = "users", ["federation"] = "plugs-connected", ["public-links"] = "link-simple", ["restrictions"] = "shield-check",
    ["customization"] = "paint-brush", ["yearly-review"] = "calendar-star", ["screenshots"] = "images", ["concepts"] = "star", ["linked-movies"] = "film-slate", ["identification"] = "question",
    ["catalog"] = "magnifying-glass", ["lists"] = "playlist", ["downloads"] = "download-simple", ["remote-control"] = "screencast",
    ["synced-playback"] = "users-three", ["history"] = "pulse", ["scrobble"] = "lastfm-logo", ["problem-reports"] = "flag",
    ["sign-in"] = "key", ["library-management"] = "books", ["conversion"] = "graphics-card", ["monitoring"] = "broom",
    ["alerts"] = "bell", ["server-defaults"] = "sliders-horizontal", ["connections"] = "puzzle-piece", ["migration"] = "arrow-square-in",
    ["contributing"] = "hand-waving", ["architecture"] = "cube", ["developing"] = "code", ["clients"] = "devices",
    ["design"] = "palette", ["releasing"] = "rocket-launch",
    ["ui-layout"] = "paint-brush", ["inherited-settings"] = "sliders-horizontal", ["background-tasks"] = "pulse", ["server-behavior"] = "wrench",
    ["library-processing"] = "books", ["music-identification"] = "vinyl-record", ["video-playback"] = "film-slate", ["desktop-video"] = "play-circle",
    ["picture-in-picture"] = "images", ["playback-bookmarks"] = "flag", ["transcoding-internals"] = "graphics-card", ["hls-timestamps"] = "list-dashes",
    ["music-playback"] = "music-notes", ["offline-downloads"] = "download-simple", ["discovery"] = "compass", ["discovery-client"] = "magnifying-glass",
    ["media-requests"] = "paper-plane-tilt", ["wishes-and-reports"] = "tray", ["recommendations"] = "sparkle", ["retrospective"] = "calendar-star",
    ["accounts-internals"] = "users", ["native-sign-in"] = "key", ["federation-internals"] = "plugs-connected", ["public-shares"] = "link-simple",
    ["integrations-internals"] = "puzzle-piece", ["opensubsonic"] = "headphones"
};

// What each space opens with: a picture of the app, then the first pages to read.
var openings = new Dictionary<string, (string Picture, string[] Pages)>
{
    ["use"] = ("site/src/captures/tv-home-{lang}.jpg", ["first-steps", "install-apps", "help"]),
    ["admin"] = ("site/src/captures/diagnostics-{lang}.jpg", ["quick-start", "libraries", "accounts"]),
    ["develop"] = ("", ["contributing", "architecture", "developing"]),
    ["features"] = ("site/src/captures/discover-{lang}.jpg", ["apps", "playback", "customization"])
};

var site = Path.GetDirectoryName(ScriptPath())!;
var root = Path.GetDirectoryName(site)!;
var source = Path.Combine(site, "src");
var output = Path.Combine(site, "dist");
var errors = new List<string>();
var edge = Environment.GetEnvironmentVariable("K7_SITE_EDGE") == "true";

var version = "";

if (args.Contains("--serve"))
{
    Serve();
    return 0;
}

return Build(clean: true) ? 0 : 1;

bool Build(bool clean)
{
    errors.Clear();
    if (clean && Directory.Exists(output))
        Directory.Delete(output, recursive: true);

    version = Regex.Match(Read("Directory.Build.props"), "<Version>(.*?)</Version>").Groups[1].Value;
    CopyAssets();
    BuildLanding();
    BuildDocs("en", "en/docs/", "../../");
    BuildDocs("fr", "fr/docs/", "../../");
    BuildArrivals();

    foreach (var error in errors)
        Console.Error.WriteLine($"error: {error}");
    if (errors.Count == 0)
        Console.WriteLine($"Site built in {output}");
    return errors.Count == 0;
}

// The site on this computer, built again when a text, a picture or a style changes. Online, nginx serves the same files.
void Serve()
{
    var changed = new AutoResetEvent(true);
    var watchers = new[] { "site/src", "docs", "branding", "src/Clients/Shared/UI/wwwroot/css" }.Select(folder => Watch(folder, "*", true))
        .Append(Watch("", "CONTRIBUTING.md", false)).ToList();

    var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ContentRootPath = site });
    builder.Logging.SetMinimumLevel(LogLevel.Warning);
    builder.WebHost.UseUrls($"http://localhost:{Environment.GetEnvironmentVariable("PORT") ?? "4177"}");
    var app = builder.Build();

    Rebuild(clean: true);
    var files = new PhysicalFileProvider(output);
    // Same rules as nginx.conf.
    app.Use((context, next) =>
    {
        var path = context.Request.Path.Value!;
        if (Regex.Match(path, @"^((?:/[a-z0-9-]+)*/)(?:index|([a-z0-9-]+))\.html$") is { Success: true } old)
        {
            context.Response.Redirect(old.Groups[1].Value + old.Groups[2].Value + context.Request.QueryString);
            return Task.CompletedTask;
        }

        if (files.GetFileInfo(path + ".html").Exists)
            context.Request.Path = path + ".html";
        return next(context);
    });
    app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = files,
        OnPrepareResponse = context => context.Context.Response.Headers.CacheControl = "no-cache"
    });
    app.Start();
    Console.WriteLine($"Site on {app.Urls.First()}");

    new Thread(() => { while (true) Rebuild(clean: false); }) { IsBackground = true }.Start();
    app.WaitForShutdown();
    watchers.ForEach(w => w.Dispose());

    // Waits for a change, then for the editor to finish writing. The pages stay in place while they are built again.
    void Rebuild(bool clean)
    {
        changed.WaitOne();
        while (changed.WaitOne(200))
        {
        }

        try
        {
            Build(clean);
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"error: {exception.Message}");
        }
    }

    FileSystemWatcher Watch(string folder, string filter, bool deep)
    {
        var watcher = new FileSystemWatcher(Path.Combine(root, folder), filter) { IncludeSubdirectories = deep };
        watcher.Changed += (_, _) => changed.Set();
        watcher.Created += (_, _) => changed.Set();
        watcher.Deleted += (_, _) => changed.Set();
        watcher.Renamed += (_, _) => changed.Set();
        watcher.EnableRaisingEvents = true;
        return watcher;
    }
}

string Read(string path) => File.ReadAllText(Path.Combine(root, path));

void Write(string path, string content)
{
    var full = Path.Combine(output, path);
    Directory.CreateDirectory(Path.GetDirectoryName(full)!);
    File.WriteAllText(full, path.EndsWith(".html") ? Stamp(Shorten(edge ? AsEdge(content) : content)) : content);
}

// The addresses do without .html: nginx.conf and Serve find the file. Links to other sites stay as they are.
string Shorten(string html) => Regex.Replace(html, $@"href=""((?:{Regex.Escape(Address)})?[^"":#?]*?)(index)?\.html(?=[""#?])", m =>
    $"href=\"{(m.Groups[2].Success && m.Groups[1].Length == 0 ? "./" : m.Groups[1].Value)}");

// The site of the main branch (tag edge) describes what no release has yet: it says so, and search engines skip it.
string AsEdge(string html) => html
    .Replace("</head>", "<meta name=\"robots\" content=\"noindex\">\n</head>")
    .Replace("<body>", "<body>\n" + In(html.Contains("<html lang=\"fr\"") ? "fr" : "en",
        "<p class=\"edge\">[[Vous lisez le site de la prochaine version de K7. <a href=\"https://about.k7.kaybi.dev/fr/\">Voir la version actuelle</a>||You are reading the site of the next version of K7. <a href=\"https://about.k7.kaybi.dev/en/\">See the current version</a>]]</p>"));

// The address of a script or a style changes with its content: a browser never mixes a new page with an old script.
string Stamp(string text) => Regex.Replace(text, @"(assets/)(\w+\.(?:css|js))""", m =>
{
    var file = Path.Combine(output, "assets", m.Groups[2].Value);
    return File.Exists(file)
        ? $"{m.Groups[1].Value}{m.Groups[2].Value}?v={Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file)))[..8]}\""
        : m.Value;
});

static string In(string language, string text) => Regex.Replace(text, @"\[\[(.*?)\|\|(.*?)\]\]", m => language == "fr" ? Spaces(m.Groups[1].Value) : m.Groups[2].Value, RegexOptions.Singleline);

// In French the space before these marks never ends a line.
static string Spaces(string text) => Regex.Replace(text, " ([:;?!])", "\u00a0$1");

void Copy(string from, string to)
{
    var full = Path.Combine(output, to);
    Directory.CreateDirectory(Path.GetDirectoryName(full)!);
    File.Copy(from, full, overwrite: true);
}

void CopyAssets()
{
    foreach (var file in new[] { "img", "captures" }.SelectMany(folder => Directory.EnumerateFiles(Path.Combine(source, folder))))
    {
        // devices.png is only for the README.
        if (file.EndsWith(".jpg"))
            Copy(file, $"assets/img/{Path.GetFileName(file)}");
    }

    Copy(Path.Combine(source, "icons.svg"), "assets/icons.svg");

    foreach (var name in new[] { "site.css", "docs.css", "site.js", "docs.js", "top.js" })
        Copy(Path.Combine(source, name), $"assets/{name}");

    var ui = Path.Combine(root, "src/Clients/Shared/UI/wwwroot");
    foreach (var font in new[] { "epilogue-latin-700", "epilogue-latin-900", "manrope-latin-400", "manrope-latin-500", "manrope-latin-700" })
        Copy(Path.Combine(ui, "lib/fonts", font.Split('-')[0], "files", $"{font}-normal.woff2"), $"assets/fonts/{font}.woff2");

    // The tokens of the app itself: the mock-ups and the docs follow the product.
    var css = new[] { "tokens.css", "themes/default-dark.css", "themes/default-light.css" }
        .Select(name => File.ReadAllText(Path.Combine(ui, "css", name)));
    Write("assets/k7.css", string.Join('\n', css) + File.ReadAllText(Path.Combine(source, "top.css")));

    // The same icons as the app, in the tab and on a home screen.
    Copy(Path.Combine(ui, "assets/favicon.svg"), "assets/img/favicon.svg");
    Copy(Path.Combine(ui, "assets/icon.png"), "assets/img/icon.png");

    // To download from the brand page. The name says what they are once in a folder of downloads.
    foreach (var mark in Directory.EnumerateFiles(Path.Combine(root, "branding"), "*.svg").Where(f => Regex.IsMatch(Path.GetFileName(f), "^(logo|symbol)(-white|-black|-on-light)?\\.svg$")))
    {
        var name = Path.GetFileNameWithoutExtension(mark);
        Copy(mark, $"assets/brand/k7-{name}.svg");

        // The same drawing on its background, with a margin.
        var drawing = File.ReadAllText(mark);
        var size = Regex.Match(drawing, "width=\"(\\d+)\" height=\"(\\d+)\" viewBox=\"[^\"]*\"");
        var margin = name.StartsWith("logo") ? 16 : 10;
        var (width, height) = (int.Parse(size.Groups[1].Value) + 2 * margin, int.Parse(size.Groups[2].Value) + 2 * margin);
        var background = name.EndsWith("-black") || name.EndsWith("-on-light") ? "#e4e3d9" : "#0d0907";
        drawing = drawing.Replace(size.Value, $"width=\"{width}\" height=\"{height}\" viewBox=\"{-margin} {-margin} {width} {height}\"");
        Write($"assets/brand/k7-{name}-background.svg", new Regex(">").Replace(drawing, $">\n  <rect x=\"{-margin}\" y=\"{-margin}\" width=\"{width}\" height=\"{height}\" fill=\"{background}\"/>", 1));
    }

    Copy(Path.Combine(root, "branding/icon.png"), "assets/brand/k7-icon.png");
}

void BuildLanding()
{
    BuildPage("index.html", [("en", "en/", "../"), ("fr", "fr/", "../")]);
}

// Every page has its language in its address. The same address without it sends each visitor to theirs:
// one link for readers of several languages.
void BuildArrivals()
{
    var template = File.ReadAllText(Path.Combine(source, "language.html"));
    var english = Path.Combine(output, "en");
    foreach (var file in Directory.GetFiles(english, "*.html", SearchOption.AllDirectories))
    {
        var path = Path.GetRelativePath(english, file).Replace('\\', '/');
        var page = path.EndsWith("index.html") ? path[..^"index.html".Length] : path[..^".html".Length];
        Write(path, template
            .Replace("{{title}}", Regex.Match(File.ReadAllText(file), "<title>(.*?)</title>").Groups[1].Value)
            .Replace("{{alternates}}", Alternates(page))
            .Replace("{{root}}", path.Contains('/') ? "../" : "")
            .Replace("{{page}}", page));
    }
}

// Search engines offer each reader the page in the right language.
string Alternates(string path) => string.Join('\n', new[] { "en", "fr" }.Select(l => $"<link rel=\"alternate\" hreflang=\"{l}\" href=\"{Address}{l}/{path}\">")
    .Append($"<link rel=\"alternate\" hreflang=\"x-default\" href=\"{Address}{path}\">"));

void BuildPage(string name, (string Language, string Folder, string Prefix)[] languages)
{
    var template = File.ReadAllText(Path.Combine(source, name))
        .Replace("{{request}}", File.ReadAllText(Path.Combine(source, "scenes/request.svg")))
        .Replace("{{town}}", File.ReadAllText(Path.Combine(source, "scenes/town.svg")))
        .Replace("{{house-you}}", File.ReadAllText(Path.Combine(source, "scenes/house-you.svg")))
        .Replace("{{house-friends}}", File.ReadAllText(Path.Combine(source, "scenes/house-friends.svg")))
        .Replace("{{banner}}", File.ReadAllText(Path.Combine(source, "banner.html")))
        .Replace("{{scene}}", File.ReadAllText(Path.Combine(source, "scenes/salon.svg")).Replace("{{tapes}}", Tapes()))
        .Replace("{{themes}}", Themes())
        .Replace("{{languages}}", File.ReadAllText(Path.Combine(source, "languages.html")).Trim())
        .Replace("{{github}}", File.ReadAllText(Path.Combine(source, "github.html")).Trim())
        .Replace("{{version}}", version)
        .Replace("{{repository}}", Repository);

    // Both languages sit side by side in the template: [[francais||english]].
    foreach (var (language, folder, prefix) in languages)
    {
        var html = In(language, template)
            .Replace("{{lang}}", language)
            .Replace("{{root}}", prefix)
            .Replace("{{other}}", language == "fr" ? "../en/" : "../fr/")
            .Replace("{{alternates}}", Alternates(""))
            // In the page, right after its drawing: a file of its own comes too late for the first picture.
            .Replace("{{story}}", File.ReadAllText(Path.Combine(source, "scene.js")));
        Write($"{folder}{name}", html);
    }
}

// The palettes come from the C# source, so a theme added to K7 shows up on the site.
string Themes()
{
    var code = Read("src/Shared/K7.Shared/Theming/BuiltInThemes.cs");
    var ids = Regex.Matches(code, "const string (\\w+) = \"([^\"]+)\"").ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
    var names = new[] { "", ".en" }.Select(suffix => Regex
        .Matches(Read($"src/Clients/Shared/UI/Resources/Components/K7ThemePicker{suffix}.resx"), "name=\"ThemeName_([^\"]+)\"[^>]*>\\s*<value>(.*?)</value>")
        .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value)).ToArray();

    var themes = Regex.Matches(code, @"new\((\w+|""[^""]+""), new ThemePaletteDto\s*\{(.*?)\}\)", RegexOptions.Singleline).Select(m =>
    {
        var id = m.Groups[1].Value.Trim('"');
        id = ids.GetValueOrDefault(id, id);
        var colors = Regex.Matches(m.Groups[2].Value, "(\\w+) = \"(#[0-9a-fA-F]{6})\"")
            .ToDictionary(c => JsonNamingPolicy.CamelCase.ConvertName(c.Groups[1].Value), c => c.Groups[2].Value);
        return new { id, name = $"[[{names[0].GetValueOrDefault(id, id)}||{names[1].GetValueOrDefault(id, id)}]]", dark = m.Groups[2].Value.Contains("IsDark = true"), colors };
    }).ToList();

    if (themes.Count == 0)
        errors.Add("no theme found in BuiltInThemes.cs");

    return JsonSerializer.Serialize(themes, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
}

// The shelf: five rows of cassettes, always the same ones since the seed is fixed.
static string Tapes()
{
    string[] shells = ["#1d1b1a", "#26211f", "#1d1b1a", "#2b2523", "#7a2f22", "#234a52", "#c98a2b"];
    string[] labels = ["#efe3c8", "#e8a33b", "#d5512f", "#7fb0a6", "#efe3c8", "#f3cf7a"];
    var random = new Random(7);
    var svg = new StringBuilder();
    for (var row = 0; row < 5; row++)
    {
        var floor = 250 + row * 128;
        var x = 146.0;
        while (x < 696)
        {
            // The gap left by the cassette the child is taking.
            if (row == 1 && x > 640)
                break;
            if (random.Next(17) == 0)
            {
                x += 26;
                continue;
            }

            var width = 19 + random.Next(4);
            var height = 88 + random.Next(3) * 5;
            var tilt = random.Next(15) == 0 ? 5 : 0;
            var label = labels[random.Next(labels.Length)];
            svg.Append($"<g transform='translate({x:0} {floor}) rotate({tilt})'><rect y='-{height}' width='{width}' height='{height}' rx='1.5' fill='{shells[random.Next(shells.Length)]}'/>");
            svg.Append($"<rect x='3' y='-{height - 12}' width='{width - 6}' height='{height - 34}' fill='{label}'/><path d='M{width / 2} -{height - 20}v{20 + random.Next(26)}' stroke='#2a2220' stroke-width='2.4' stroke-dasharray='7 3 4 3' opacity='.7'/>");
            svg.Append($"<path d='M1 -{height - 1}v{height - 2}' stroke='#fff' opacity='.16'/></g>");
            x += width + 1.5 + tilt;
        }
    }

    return svg.ToString();
}

void BuildDocs(string language, string folder, string prefix)
{
    const string Screenshots = "[[Captures d'écran||Screenshots]]";
    const string Brand = "[[Logo et marque||Logo and brand]]";
    const string Feedback = "[[Un bug ou une idée ?||A bug or an idea?]]";
    var pipeline = new MarkdownPipelineBuilder()
        .UsePipeTables().UseTaskLists().UseAutoLinks().UseAlertBlocks().UseCustomContainers()
        .UseAutoIdentifiers(AutoIdentifierOptions.GitHub).UseGenericAttributes()
        .Build();
    var french = language == "fr";
    var pages = spaces.SelectMany(s => s.Pages.Select(p => (p.Source, p.Slug, Name: In(language, p.Name), Space: s.Slug, SpaceName: In(Spoken(s.Slug), s.Name))))
        // For every reader, so in no space: the home page leads to them.
        .Append((Source: "docs/pages/screenshots.md", Slug: "screenshots", Name: In(language, Screenshots), Space: "", SpaceName: "K7"))
        .Append((Source: "docs/pages/brand.md", Slug: "brand", Name: In(language, Brand), Space: "", SpaceName: "K7"))
        .Append((Source: "docs/pages/feedback.md", Slug: "feedback", Name: In(language, Feedback), Space: "", SpaceName: "K7"))
        .ToList();
    var slugs = pages.ToDictionary(p => p.Source, p => p.Slug);
    slugs["docs/README.md"] = "index";
    var texts = pages.ToDictionary(p => p.Slug, p => Localized(p.Source));
    var parsed = texts.ToDictionary(p => p.Key, p => Markdown.Parse(p.Value.Text, pipeline));
    var anchors = parsed.ToDictionary(p => p.Key, p => p.Value.Descendants<HeadingBlock>().Select(h => h.GetAttributes().Id).ToHashSet());
    var template = In(language, File.ReadAllText(Path.Combine(source, "docs.html"))
            .Replace("{{languages}}", File.ReadAllText(Path.Combine(source, "languages.html")).Trim()))
        .Replace("{{github}}", File.ReadAllText(Path.Combine(source, "github.html")).Trim())
        .Replace("{{lang}}", language).Replace("{{root}}", prefix).Replace("{{home}}", "../")
        .Replace("{{version}}", version).Replace("{{repository}}", Repository);
    var search = new List<object>();

    // A guide added to docs/ must be listed above, or nobody will find it here.
    foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "docs"), "*.md", SearchOption.AllDirectories))
    {
        var relative = Path.GetRelativePath(root, file).Replace('\\', '/').Replace(".fr.md", ".md");
        if (relative == "docs/README.md" || relative.StartsWith("docs/user/") || relative.StartsWith("docs/admin/"))
            continue; // Only links to the pages, for older addresses.
        if (french && !slugs.ContainsKey(relative))
            errors.Add($"{relative} is not listed in site/build.cs");
    }

    for (var i = 0; i < pages.Count; i++)
    {
        var page = pages[i];
        var document = parsed[page.Slug];
        foreach (var link in document.Descendants<LinkInline>())
            link.Url = link.IsImage ? Picture(link, page.Source) : Rewrite(link.Url, page.Source, page.Slug);
        foreach (var tab in document.Descendants<CustomContainer>().Where(c => c.Info == "tab"))
            tab.GetAttributes().AddProperty("data-title", tab.Arguments ?? "");
        foreach (var gallery in document.Descendants<CustomContainer>().Where(c => c.Info == "gallery" && !string.IsNullOrEmpty(c.Arguments)))
            gallery.GetAttributes().AddClass(gallery.Arguments!);
        if (texts[page.Slug].Translated)
            foreach (var literal in document.Descendants<LiteralInline>())
                literal.Content = new Markdig.Helpers.StringSlice(Spaces(literal.Content.ToString()));

        var headings = document.Descendants<HeadingBlock>().ToList();
        var title = headings.Count > 0 ? Text(headings[0]) : page.Name;
        AddToSearch(document, page.Slug, $"{page.SpaceName} - {page.Name}", title);
        var body = Polish(document.ToHtml(pipeline));
        if (page.Slug == "brand")
            body = body.Replace("<!-- logos -->", Marks("logo")).Replace("<!-- symbols -->", Marks("symbol")).Replace("<!-- colors -->", Colors());
        if (icons.TryGetValue(page.Slug, out var icon))
            body = Regex.Replace(body, "(<h1[^>]*>)", $"$1{Icon(icon)}");
        body = page.Space == "features" ? new Regex("(?<=</h1>\\s*<p>.*?</p>)", RegexOptions.Singleline).Replace(body, Guides(page.Slug), 1) : body + Features(page.Slug, page.Space);
        if (texts[page.Slug].Notice is { } notice)
            body = $"<p class=\"notice\" lang=\"fr\">{notice}</p>{body}";

        var toc = string.Concat(headings.Where(h => h.Level is 2 or 3)
            .Select(h => $"<a class=\"l{h.Level}\" href=\"#{h.GetAttributes().Id}\">{WebUtility.HtmlEncode(Text(h))}</a>"));
        var pager = page.Space == "" ? "" : (i > 0 && pages[i - 1].Space == page.Space ? $"<a href=\"{pages[i - 1].Slug}.html\"><small>{In(Spoken(page.Space), "[[Précédent||Previous]]")}</small>{pages[i - 1].Name}</a>" : "<span></span>")
            + (i < pages.Count - 1 && pages[i + 1].Space == page.Space ? $"<a class=\"next\" href=\"{pages[i + 1].Slug}.html\"><small>{In(Spoken(page.Space), "[[Suivant||Next]]")}</small>{pages[i + 1].Name}</a>" : "");
        Write($"{folder}{page.Slug}.html", Page(title, page.Slug, page.Space, body, toc, pager,
            $"<a class=\"edit\" href=\"{Repository}/edit/main/{texts[page.Slug].Source}\">{In(Spoken(page.Space), "[[Proposer une correction sur GitHub||Suggest a correction on GitHub]]")}</a>" + (page.Slug == "feedback" ? "" : $"<a class=\"edit\" href=\"feedback.html\">{In(Spoken(page.Space), Feedback)}</a>"),
            french && !texts[page.Slug].Translated ? "en" : language, page.Slug == "screenshots" ? "layout alone wide" : page.Space == "" ? "layout alone" : "layout"));
    }

    // The home page leads to the spaces with pictures, a space to its pages with icons. No side menu there:
    // the page is the menu.
    Write($"{folder}index.html", Page("Documentation", "index", "", $"<h1>{In(language, "[[Que voulez-vous faire ?||What do you want to do?]]")}</h1><div class=\"doors\">"
        + string.Concat(spaces.Where(s => s.Slug != "features").Select(s =>
            $"<section><a class=\"shot\" href=\"{s.Slug}.html\" tabindex=\"-1\" aria-hidden=\"true\">{Opening(s.Slug)}</a><h2><a href=\"{s.Slug}.html\">{In(language, s.Name)}</a>{(Spoken(s.Slug) == language ? "" : EnglishFlag())}</h2><ul class=\"links\">{string.Concat(openings[s.Slug].Pages.Select(Entry))}</ul></section>"))
        + $"</div><p class=\"aside\">{Icon("sparkle")}<a href=\"features.html\">{In(language, spaces[^1].Name)}</a> <span>{In(language, spaces[^1].Text)}</span></p>"
        + $"<p class=\"aside\">{Icon("images")}<a href=\"screenshots.html\">{In(language, Screenshots)}</a> <span>{In(language, "[[Tout K7 en images.||All of K7 in pictures.]]")}</span></p>"
        + $"<p class=\"aside\">{Icon("palette")}<a href=\"brand.html\">{In(language, Brand)}</a> <span>{In(language, "[[Pour parler de K7 dans un article ou une liste.||To talk about K7 in an article or a list.]]")}</span></p>"
        + $"<p class=\"aside\">{Icon("chat-circle-text")}<a href=\"feedback.html\">{pages[^1].Name}</a> <span>{In(language, "[[Écrivez au développeur de K7, sur GitHub.||Write to the developer of K7, on GitHub.]]")}</span></p>", "", "", "", language, "layout home"));
    foreach (var space in spaces)
    {
        var spoken = Spoken(space.Slug);
        var name = In(spoken, space.Name);
        var intro = $"<h1>{name}</h1><p>{In(spoken, space.Text)}</p>";
        var first = space.Pages[0];
        var sections = string.Concat(space.Pages.Select((p, i) =>
            (i == 0 ? $"<section><h2>{In(spoken, space.Slug == "features" ? "[[Principes||Principles]]" : "[[Commencer||Start]]")}</h2><ul class=\"links\">" : groups.TryGetValue(p.Slug, out var g) ? $"</ul></section><section><h2>{In(spoken, g)}</h2><ul class=\"links\">" : "") + Entry(p.Slug)));
        Write($"{folder}{space.Slug}.html", Page(name, space.Slug, space.Slug,
            $"<div class=\"opening\"><div>{intro}<a class=\"go\" href=\"{first.Slug}.html\">{In(spoken, first.Name)}{Icon("arrow-right")}</a></div>{(openings.ContainsKey(space.Slug) ? $"<div class=\"shot\">{Opening(space.Slug)}</div>" : "")}</div><div class=\"index\">{sections}</ul></section></div>", "", "", "", spoken, "layout home"));
    }

    Write($"{folder}search.json", JsonSerializer.Serialize(search));

    static bool IsShort(string path) => path.StartsWith("docs/pages/");

    // From what K7 does to how to use it, set it up and change it.
    string Guides(string feature)
    {
        if (related[feature].Length == 0)
            return "";
        var guides = related[feature].Select(slug => pages.Single(p => p.Slug == slug)).GroupBy(p => p.Space)
            .Select(g => $"<div><b>{In(language, spaces.Single(s => s.Slug == g.Key).Name)}</b>{string.Concat(g.Select(p => $"<a href=\"{p.Slug}.html\"{(Spoken(p.Space) == language ? "" : " lang=\"en\" hreflang=\"en\"")}>{p.Name}</a>"))}</div>");
        return $"<nav class=\"related\" aria-label=\"{In(language, "[[Guides de cette fonction||Guides of this feature]]")}\">{string.Concat(guides)}</nav>";
    }

    // And back, for the rules behind a guide.
    string Features(string guide, string space)
    {
        var features = pages.Where(p => p.Space == "features" && related[p.Slug].Contains(guide)).Select(p => p.Slug).ToList();
        if (features.Count == 0)
            return "";
        var spoken = Spoken(space);
        var names = spaces[^1].Pages.Where(p => features.Contains(p.Slug)).Select(p => $"<a href=\"{p.Slug}.html\">{In(spoken, p.Name)}</a>");
        return $"<nav class=\"related back\" aria-label=\"{In(spoken, spaces[^1].Name)}\"><div><b>{In(spoken, "[[La fonction en détail||The feature in detail]]")}</b>{string.Concat(names)}</div></nav>";
    }

    // The files of branding/, each on the background it is made for.
    string Marks(string mark)
    {
        var cards = new[] { ("", "dark", "[[En couleur, sur fond sombre||In color, on dark]]"), ("-on-light", "light", "[[En couleur, sur fond clair||In color, on light]]"), ("-white", "dark", "[[Uni, sur fond sombre||Plain, on dark]]"), ("-black", "light", "[[Uni, sur fond clair||Plain, on light]]") }
            .Select(c => Card($"k7-{mark}{c.Item1}", c.Item2, In(language, c.Item3), true));
        if (mark == "symbol")
            cards = cards.Append(Card("k7-icon", "dark", In(language, "[[Icône carrée, 512 px||Square icon, 512 px]]"), false));
        return $"<div class=\"marks {mark}\">{string.Concat(cards)}</div>";

        string Card(string file, string background, string name, bool vector)
        {
            var path = $"{prefix}assets/brand/{file}";
            var links = vector
                ? Links("", In(language, "[[Transparent||Transparent]]")) + Links("-background", In(language, "[[Avec fond||Background]]"))
                : $"<span>{In(language, "[[Avec fond||Background]]")}<a href=\"{path}.png\" download aria-label=\"PNG, {name}\">PNG</a></span>";
            return $"<figure><span class=\"{background}\"><img src=\"{path}.{(vector ? "svg" : "png")}\" alt=\"\"></span><figcaption><b>{name}</b>{links}</figcaption></figure>";

            string Links(string variant, string label) =>
                $"<span>{label}<a href=\"{path}{variant}.svg\" download aria-label=\"SVG, {name}, {label}\">SVG</a><button type=\"button\" data-png=\"{path}{variant}.svg\" aria-label=\"PNG, {name}, {label}\">PNG</button></span>";
        }
    }

    string Colors() => "<div class=\"colors\">" + string.Concat(new[]
    {
        ("#d9b060", "[[Or, sur fond sombre||Gold, on dark]]"), ("#f3ecde", "[[Crème||Cream]]"), ("#0d0907", "[[Fond sombre||Dark background]]"),
        ("#a67c32", "[[Or, sur fond clair||Gold, on light]]"), ("#262420", "[[Encre||Ink]]"), ("#e4e3d9", "[[Fond clair||Light background]]")
    }.Select(c => $"<button type=\"button\" data-color=\"{c.Item1}\"><i style=\"background:{c.Item1}\"></i>{In(language, c.Item2)}<code>{c.Item1}</code></button>")) + "</div>";

    string Spoken(string space) => space == "develop" ? "en" : language;

    string EnglishFlag() => $"<span class=\"english\" role=\"img\" aria-label=\"en anglais\" title=\"En anglais\">{Regex.Matches(File.ReadAllText(Path.Combine(source, "languages.html")), "<svg class=\"flag\".*?</svg>")[1].Value}</span>";

    string Icon(string name)
    {
        if (!File.ReadAllText(Path.Combine(source, "icons.svg")).Contains($"id=\"{name}\""))
            errors.Add($"no icon {name} in site/src/icons.svg");
        return $"<svg class=\"icon\" aria-hidden=\"true\"><use href=\"{prefix}assets/icons.svg#{name}\"/></svg>";
    }

    string Entry(string slug)
    {
        var page = pages.First(p => p.Slug == slug);
        var icon = icons.GetValueOrDefault(slug);
        if (icon is null)
            errors.Add($"{slug} has no icon in site/build.cs");
        return $"<li><a href=\"{slug}.html\">{(icon is null ? "" : Icon(icon))}{page.Name}</a></li>";
    }

    string Opening(string space)
    {
        if (space == "develop")
            return "<span class=\"terminal\" aria-hidden=\"true\"><code><i>$</i> git clone kaybi-gh/K7\n<i>$</i> cd K7\n<i>$</i> dotnet run --project\n    src/Shared/Aspire/AppHost\n\n<b>postgres</b>       Running\n<b>k7-server</b>      Running\n<b>design-system</b>  Running</code></span>";

        var file = Path.Combine(root, openings[space].Picture.Replace("{lang}", language));
        var (width, height) = JpegSize(file);
        return $"<img src=\"{prefix}assets/img/{Path.GetFileName(file)}\" alt=\"\" width=\"{width}\" height=\"{height}\">";
    }

    string Page(string title, string slug, string space, string body, string toc, string pager, string edit, string textLanguage, string layout = "layout")
    {
        var tabs = string.Concat(spaces.Select(s => $"<a href=\"{s.Slug}.html\"{(s.Slug == "features" ? " class=\"minor\"" : "")}{(s.Slug == space ? " aria-current=\"true\"" : "")}>{In(language, s.Name)}</a>"))
            + $"<a href=\"screenshots.html\" class=\"minor\"{(slug == "screenshots" ? " aria-current=\"page\"" : "")}>{In(language, Screenshots)}</a>";
        var nav = "";
        if (space != "")
        {
            var current = spaces.First(s => s.Slug == space);
            var links = string.Concat(current.Pages.Select(p =>
                $"{(groups.TryGetValue(p.Slug, out var group) ? $"<h3>{In(language, group)}</h3>" : "")}<a href=\"{p.Slug}.html\"{(p.Slug == slug ? " aria-current=\"page\"" : "")}>{In(language, p.Name)}</a>"));
            nav = $"<h2><a href=\"{current.Slug}.html\">{In(Spoken(space), current.Name)}</a></h2>{links}";
        }

        // On a phone, one menu holds the spaces, the pages of the current one and the way out.
        var drawer = "<b>Documentation</b>"
            + string.Concat(new[] { ("use", "play-circle"), ("admin", "sliders-horizontal"), ("develop", "code"), ("features", "sparkle"), ("screenshots", "images") }.Select(s =>
                $"<a href=\"{s.Item1}.html\"{(s.Item1 == slug ? " aria-current=\"page\"" : s.Item1 == space ? " aria-current=\"true\"" : "")}>{Icon(s.Item2)}{In(language, s.Item1 == "screenshots" ? Screenshots : spaces.First(x => x.Slug == s.Item1).Name)}</a>"))
            + (nav == "" ? "" : $"<div class=\"pages\" lang=\"{Spoken(space)}\">{nav}</div>")
            + $"<b>{In(language, "[[Liens||Links]]")}</b><a href=\"../\">{Icon("globe")}{In(language, "[[Accueil||Home]]")}</a><a href=\"https://k7.kaybi.dev\">{Icon("rocket-launch")}{In(language, "[[Démo||Demo]]")}</a>"
            + File.ReadAllText(Path.Combine(source, "github.html")).Trim().Replace("{{repository}}", Repository).Replace("<span class=\"count\"", "GitHub<span class=\"count\"");

        return template.Replace("{{title}}", WebUtility.HtmlEncode(title)).Replace("{{tabs}}", tabs).Replace("{{drawer}}", drawer).Replace("{{nav}}", nav).Replace("{{contents}}", In(Spoken(space), "[[Sommaire||Contents]]")).Replace("{{menu-lang}}", Spoken(space)).Replace("{{toc}}", toc)
            .Replace("{{layout}}", layout)
            .Replace("{{other}}", $"{prefix}{(french ? "en" : "fr")}/docs/{slug}.html")
            .Replace("{{alternates}}", Alternates(slug == "index" ? "docs/" : $"docs/{slug}")).Replace("{{text-lang}}", textLanguage)
            .Replace("{{pager}}", pager).Replace("{{edit}}", edit).Replace("{{body}}", body);
    }

    // The first line of a French page names the English text it was translated from. Once the English
    // changes, the build says so and the page tells the reader.
    (string Source, string Text, bool Translated, string? Notice) Localized(string path)
    {
        var english = Read(path);
        var translation = path.Replace(".md", ".fr.md");
        if (!french)
            return (path, english, true, null);
        if (!File.Exists(Path.Combine(root, translation)))
            return (path, english, false, IsShort(path) ? Spaces("Cette page n'existe qu'en anglais pour le moment.") : null);

        var text = Read(translation);
        var stamp = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(english.ReplaceLineEndings("\n"))))[..8];
        var upToDate = text.StartsWith($"<!-- english: {stamp} -->");
        if (!upToDate)
            Console.WriteLine($"warning: {translation} is older than the English page. Once updated, start it with <!-- english: {stamp} -->");
        return (translation, text, true, upToDate ? null : "La version anglaise de cette page est plus récente.");
    }

    // The language of the page is part of the name of its pictures: request-{lang}.jpg.
    string Picture(LinkInline link, string from)
    {
        var full = Path.GetFullPath(Path.Combine(root, Path.GetDirectoryName(from)!, link.Url!.Replace("{lang}", language).Replace("%7Blang%7D", language)));
        if (!File.Exists(full))
        {
            errors.Add($"{from}: no picture {link.Url}");
            return link.Url;
        }

        if (full.EndsWith(".svg"))
            return full.Replace('\\', '/');

        var (width, height) = JpegSize(full);
        link.GetAttributes().AddProperty("width", width.ToString());
        link.GetAttributes().AddProperty("height", height.ToString());
        link.GetAttributes().AddProperty("loading", "lazy");
        if (!full.StartsWith(source))
            errors.Add($"{from}: {link.Url} belongs in site/src/captures or site/src/img");
        return $"{prefix}assets/img/{Path.GetFileName(full)}";
    }

    string Polish(string html)
    {
        html = Regex.Replace(Drawings(html), "<table.*?</table>", m => $"<div class=\"wide\" tabindex=\"0\">{m.Value}</div>", RegexOptions.Singleline);
        html = Regex.Replace(html, "<p>(<img src=\"([^\"]+)\"[^>]*>)</p>", m =>
        {
            var caption = Regex.Match(m.Value, " title=\"([^\"]*)\"");
            return $"<figure><a href=\"{m.Groups[2].Value}\">{(caption.Success ? m.Groups[1].Value.Replace(caption.Value, "") : m.Groups[1].Value)}</a>{(caption.Success ? $"<figcaption>{caption.Groups[1].Value}</figcaption>" : "")}</figure>";
        });
        html = Regex.Replace(html, "<details>(\\s*<summary>(.*?)</summary>)", m => $"<details id=\"{FoldId(m.Groups[2].Value)}\">{(french ? Spaces(m.Groups[1].Value) : m.Groups[1].Value)}");
        if (Regex.IsMatch(html, @"\[!(NOTE|TIP|IMPORTANT|WARNING|CAUTION)\]"))
            errors.Add("a [!NOTE] or [!TIP] block only works outside of ::: blocks");
        if (french)
            foreach (var (from, to) in new[] { ("Note", "À noter"), ("Tip", "Astuce"), ("Important", "Important"), ("Warning", "Attention"), ("Caution", "Danger") })
                html = html.Replace($"</svg>{from}</p>", $"</svg>{to}</p>");
        return html;
    }

    // Links between guides stay on the site. Links to anything else in the repository go to GitHub.
    string? Rewrite(string? url, string from, string slug)
    {
        if (string.IsNullOrEmpty(url) || Regex.IsMatch(url, "^[a-z][a-z0-9+.-]*:"))
            return url;

        var parts = url.Split('#', 2);
        var anchor = parts.Length > 1 ? parts[1] : null;
        var target = slug;
        if (parts[0].Length > 0)
        {
            var full = Path.GetFullPath(Path.Combine(root, Path.GetDirectoryName(from)!, parts[0]));
            var relative = Path.GetRelativePath(root, full).Replace('\\', '/').TrimEnd('/');
            if (!slugs.TryGetValue(relative, out target!))
            {
                var isDirectory = Directory.Exists(full);
                if (!isDirectory && !File.Exists(full))
                    errors.Add($"{from}: broken link {url}");
                return $"{Repository}/{(isDirectory ? "tree" : "blob")}/main/{relative}{(anchor is null ? "" : $"#{anchor}")}";
            }
        }

        if (anchor is not null && anchors.TryGetValue(target, out var known) && !known.Contains(anchor))
            errors.Add($"{from}: no heading for {url}");
        return parts[0].Length == 0 ? url : $"{target}.html{(anchor is null ? "" : $"#{anchor}")}";
    }

    void AddToSearch(MarkdownDocument document, string slug, string name, string title)
    {
        var heading = title;
        var id = "";
        var text = new StringBuilder();
        var found = new HashSet<string>();
        var section = (heading, id);
        foreach (var block in document)
        {
            if (block is HeadingBlock h)
            {
                Flush();
                heading = Text(h);
                id = h.Level == 1 ? "" : h.GetAttributes().Id ?? "";
                section = (heading, id);
                continue;
            }

            // A folded question is a result of its own.
            if (block is HtmlBlock html)
            {
                var line = html.Lines.ToString();
                if (Regex.Match(line, "<summary>(.*?)</summary>") is { Success: true } summary)
                {
                    Flush();
                    (heading, id) = (summary.Groups[1].Value, FoldId(summary.Groups[1].Value));
                }
                else if (line.Contains("</details>"))
                {
                    Flush();
                    (heading, id) = section;
                }

                continue;
            }

            foreach (var leaf in block is LeafBlock single ? [single] : ((ContainerBlock)block).Descendants<LeafBlock>())
                text.Append(leaf is CodeBlock code ? code.Lines.ToString() : Text(leaf)).Append(' ');
        }

        Flush();

        void Flush()
        {
            // The section around folded questions comes back empty after each of them.
            if (text.Length > 0 || (id.Length > 0 && !found.Contains(id)))
                search.Add(new { p = name, h = heading, u = $"{slug}{(id.Length > 0 ? $"#{id}" : "")}", t = Regex.Replace(text.ToString(), @"\s+", " ").Trim() });
            found.Add(id);
            text.Clear();
        }
    }
}

static string FoldId(string question) => "q-" + Regex.Replace(question.ToLowerInvariant(), @"[^\w]+", "-").Trim('-');

// Drawings are written into the page, so that they follow its theme and its fonts. The text of the picture describes them.
static string Drawings(string html) => Regex.Replace(html, "(<p>)?<img src=\"([^\"]+\\.svg)\"([^>]*)>(</p>)?", m =>
{
    var alt = Regex.Match(m.Groups[3].Value, "alt=\"([^\"]*)\"").Groups[1].Value;
    var drawing = File.ReadAllText(m.Groups[2].Value);
    var (tag, role) = m.Groups[1].Success ? ("div", $"class=\"drawing\" tabindex=\"0\" role=\"img\" aria-label=\"{alt}\"") : ("span", "class=\"drawing\" aria-hidden=\"true\"");
    return $"<{tag} {role}>{drawing}</{tag}>";
});

// Width and height of a JPEG, so that the text does not jump when the picture arrives.
static (int Width, int Height) JpegSize(string path)
{
    var bytes = File.ReadAllBytes(path);
    for (var i = 2; i + 8 < bytes.Length; i += 2 + (bytes[i + 2] << 8) + bytes[i + 3])
        if (bytes[i + 1] is >= 0xC0 and <= 0xC2)
            return ((bytes[i + 7] << 8) + bytes[i + 8], (bytes[i + 5] << 8) + bytes[i + 6]);
    return (0, 0);
}

static string Text(LeafBlock block) => string.Concat(block.Inline?.Descendants().Select(i => i switch
{
    LiteralInline literal => literal.Content.ToString(),
    CodeInline code => code.Content,
    LineBreakInline => " ",
    _ => ""
}) ?? []);

static string ScriptPath([CallerFilePath] string path = "") => path;
