using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using K7.Demo.Capture;
using Microsoft.Playwright;

namespace K7.Demo.Site;

/// <summary>Every picture of the site: the page it shows, what it takes to get there and the part to keep.</summary>
internal static partial class SiteShots
{
    private const string PhoneAgent =
        "Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36";

    private static readonly CaptureProfile _wide = new() { Viewport = new(1600, 900) };
    private static readonly CaptureProfile _tv = new() { Viewport = new(1920, 1080), Platform = "tv" };
    private static readonly CaptureProfile _phone = new()
    {
        Viewport = new(412, 915),
        DeviceScaleFactor = 2,
        IsMobile = true,
        UserAgent = PhoneAgent
    };

    private static readonly Crop _wideCrop = new(0, 0, 1600, 900, 1280);
    private static readonly Crop _tvCrop = new(0, 0, 1920, 1080, 1600);
    private static readonly Crop _phoneCrop = new(0, 0, 412, 915, 520);

    public static IReadOnlyList<SiteShot> All { get; } =
    [
        // Landing page: the layouts.
        Look("look-nav-1", _wide, _wideCrop, Home(dot: 1)),
        Look("look-nav-2", _wide, _wideCrop, Home(dot: 1), nav: "Bar"),
        Look("look-nav-3", _wide, _wideCrop, Home(dot: 1), nav: "FeedRow"),
        Look("look-home-1", _wide, _wideCrop, Home(dot: 2)),
        Look("look-home-2", _wide, _wideCrop, Home(dot: null), rows: "Landscape"),
        Look("look-home-3", _wide, _wideCrop, Home(dot: 2), rows: "Carousel", firstRow: "Featured"),
        Look("look-movie-1", _wide, _wideCrop, Movie, skin: MediaPages()),
        Look("look-movie-2", _wide, _wideCrop, Movie, skin: MediaPages(("mediaPageHero", "Cut"), ("mediaPageHeroSize", "Half"), ("mediaPagePoster", true))),
        Look("look-movie-3", _wide, _wideCrop, Movie, skin: MediaPages(("mediaPageHero", "Banner"), ("mediaPageHeroSize", "Half"))),
        Look("look-player-1", _wide, _wideCrop, Music, skin: AudioPlayer()),
        Look("look-player-2", _wide, _wideCrop, RoundPlayer, skin: AudioPlayer(("audioLayout", "Centered"), ("audioArtwork", "Round"), ("audioSeek", "Ring"), ("audioBackground", "Gradient"))),
        Look("look-player-3", _wide, _wideCrop, Music, skin: AudioPlayer(("audioLayout", "Centered"), ("audioSeek", "Bar"), ("audioBackground", "Plain"))),

        // Landing page: the screens.
        Look("tv-home", _tv, _tvCrop, Home(dot: null)),
        Look("tv-movies", _tv, _tvCrop, Movie),
        Look("tv-series", _tv, _tvCrop, Serie),
        Look("tv-music", _tv, _tvCrop, Music),
        Look("phone-home", _phone, _phoneCrop, Home(dot: 0)),
        Look("phone-movies", _phone, _phoneCrop, Movie),
        Look("phone-series", _phone, _phoneCrop, Serie),
        Look("phone-music", _phone, _phoneCrop, Music),
        new("discover", _wide, _wideCrop, Discover) { Prepare = PrepareDiscoverAsync, Quality = 0.85f },
        new("discover-phone", _phone, new(0, 0, 412, 590, 720), Discover) { Prepare = PrepareDiscoverAsync, Quality = 0.85f },
        new("link-child", _phone, new(39, 370, 334, 322, 668), LinkChild) { Prepare = PrepareChildrenAsync, Quality = 0.88f },

        // Documentation: the app.
        new("card-menu", Desk(1100), new(30, 165, 700, 668, 1050), CardMenu) { IsFiction = true },
        new("avatar-menu", Desk(1100), new(740, 0, 540, 390, 810), AvatarMenu) { IsFiction = true },
        new("controls", Desk(720), new(0, 270, 1280, 450, 1280), Controls) { IsFiction = true, IsWordless = true, HasOtherDevice = true },
        new("title", Desk(), new(0, 0, 1280, 800, 1440), stage => stage.GoAsync("/discover/series/k7-polar", 4500)) { Prepare = PrepareRequestsAsync },
        new("request", Desk(), new(390, 63, 499, 673, 748), Request) { Prepare = PrepareRequestsAsync },
        new("requests", Desk(), new(0, 0, 1280, 620, 1440), Requests) { Prepare = PrepareRequestsAsync },
        new("stats", Desk(), new(0, 62, 1280, 400, 1280), Stats),

        // Documentation: the settings.
        Settings("appearance", "/settings/interface/appearance", 655),
        Settings("settings-home", "/settings/interface/home", 655),
        Settings("privacy", "/settings/social", 655, stage => stage.ClickTextAsync("Choisir contenu par contenu", "Choose for each kind of content", 1300)),
        Settings("tracks", "/settings/video-playback", 715),

        // Documentation: the administration.
        Settings("diagnostics", "/admin/diagnostics", 690),
        Settings("previews", "/admin/shares/link-previews", 480),
        new("transcoding", Desk(), new(0, 0, 1280, 620, 1440), stage => stage.GoAsync("/admin/video-playback/transcoding")),
        new("library", Desk(), new(292, 87, 697, 624, 1045), NewLibrary),
        new("restriction", Desk(), new(388, 115, 500, 568, 750), Restriction),
        new("rule", Desk(), new(288, 38, 700, 716, 1050), async stage =>
        {
            await stage.GoAsync("/admin/notifications");
            await stage.ClickTextAsync("Créer une règle", "Create rule", 1300);
        }),
        new("users", Desk(900), new(296, 88, 960, 700, 1280), async stage =>
        {
            await stage.GoAsync("/admin/users");
            await stage.ClickTextAsync("Camille", "Camille", 1300);
        }),
        new("streams", Desk(900), new(296, 268, 960, 530, 1280), stage => stage.GoAsync("/admin/dashboard")) { Prepare = PrepareStreamsAsync }
    ];

    private static CaptureProfile Desk(int height = 800) => new() { Viewport = new(1280, height), DeviceScaleFactor = 1.5f };

    private static SiteShot Settings(string name, string path, int height, Func<Stage, Task>? then = null) =>
        new(name, Desk(), new(290, 85, 960, height, 1440), async stage =>
        {
            await stage.GoAsync(path);
            if (then is not null)
                await then(stage);
            await stage.ReplaceTextAsync("Pioneer One", stage.In("Station Boréale", "Station Borealis"));
        });

    private static SiteShot Look(
        string name,
        CaptureProfile profile,
        Crop crop,
        Func<Stage, Task> drive,
        JsonObject? skin = null,
        string? nav = null,
        string? rows = null,
        string? firstRow = null) => new(name, profile, crop, drive)
        {
            IsFiction = true,
            Quality = 0.85f,
            Prepare = async (context, fiction) =>
            {
                var isFrench = fiction.IsFrench;
                if (skin is not null)
                    await context.RouteAsync("**/api/server-info", route => route.EditAsync(info => info["defaultSkins"] = skin.DeepClone()));
                await AnswerAsync(context, "**/preferences/home-layout", HomeLayout(isFrench, rows, firstRow));
                if (nav is not null)
                    await AnswerAsync(context, "**/preferences/custom-nav", CustomNav(isFrench, nav));

                // A round cover would cut its title in half.
                if (name == "look-player-2")
                {
                    await context.RouteAsync($"**/api/metadata-pictures/{Fiction.PictureId("cover-waves")}*", route => route.FulfillAsync(new()
                    {
                        ContentType = "image/svg+xml",
                        Headers = new Dictionary<string, string> { ["access-control-allow-origin"] = "*" },
                        Body = SvgText().Replace(fiction.Svg("cover-waves"), "")
                    }));
                }
            }
        };

    private static JsonObject MediaPages(params (string Name, JsonNode Value)[] options) => Skin("mediaPagesOwn", options);

    private static JsonObject AudioPlayer(params (string Name, JsonNode Value)[] options) => Skin("audioPlayerOwn", options);

    private static JsonObject Skin(string scope, (string Name, JsonNode Value)[] options)
    {
        var skin = new JsonObject { [scope] = true };
        foreach (var (name, value) in options)
            skin[name] = value;
        return skin;
    }

    /// <summary>Answers a read with this data. A capture never writes a preference.</summary>
    private static Task AnswerAsync(IBrowserContext context, string address, JsonNode json) =>
        context.RouteAsync(address, route => route.Request.Method == "GET" ? route.JsonAsync(json) : route.AbortAsync());

    private static JsonObject HomeLayout(bool isFrench, string? rows, string? firstRow)
    {
        JsonObject Row(string id, string title, string display, int order, string? group)
        {
            var row = new JsonObject
            {
                ["id"] = id,
                ["title"] = title,
                ["displayType"] = order == 0 ? firstRow ?? rows ?? display : rows ?? display,
                ["orderBy"] = new JsonArray("CreatedDesc"),
                ["pageSize"] = 20,
                ["continueWatching"] = false,
                ["isVisible"] = order > 0 || rows is null || firstRow is not null,
                ["order"] = order
            };
            if (group is null)
            {
                row["autoAdvanceSeconds"] = 60;
                row["mediaTypes"] = new JsonArray("Movie", "Serie");
            }
            else
            {
                row["libraryGroupIds"] = new JsonArray(group);
            }

            return row;
        }

        return new JsonObject
        {
            ["rows"] = new JsonArray(
                Row("f1c7b000-0000-4000-8000-000000000001", isFrench ? "À la une" : "Showcase", "FeaturedBleed", 0, null),
                Row(Fiction.MoviesGroup, $"NewlyAddedIn|{(isFrench ? "Films" : "Movies")}", "Carousel", 1, Fiction.MoviesGroup),
                Row(Fiction.SeriesGroup, $"NewlyAddedIn|{(isFrench ? "Séries" : "Series")}", "Carousel", 2, Fiction.SeriesGroup),
                Row(Fiction.MusicGroup, $"NewlyAddedIn|{(isFrench ? "Musique" : "Music")}", "Carousel", 3, Fiction.MusicGroup))
        };
    }

    private static JsonObject CustomNav(bool isFrench, string placement)
    {
        static string Id(int number) => $"00000000-0000-4000-8000-{number:D12}";
        static JsonObject Shortcut(int number, string kind, string title, string color, string picture) => new()
        {
            ["id"] = Id(number),
            ["kind"] = kind,
            ["targetId"] = Id(number),
            ["title"] = title,
            ["cardColor"] = color,
            ["coverPictureId"] = Fiction.PictureId(picture)
        };
        static JsonObject Page(int number, string route) => new() { ["id"] = Id(number), ["kind"] = "AppRoute", ["route"] = route };

        var nav = new JsonObject
        {
            ["enabled"] = true,
            ["placement"] = placement,
            ["barShowIcons"] = true,
            ["showRowOnHome"] = true,
            ["showBarOnHome"] = true,
            ["showBarOnExplore"] = true,
            ["showOnDesktop"] = true,
            ["showOnTv"] = true,
            ["showOnPhone"] = false,
            ["items"] = new JsonArray(
                Shortcut(1, "Collection", "Super collection", "#143C50", "back-road"),
                Shortcut(2, "Playlist", isFrench ? "Playlist de folie" : "Awesome playlist", "#501450", "cover-pop"),
                Page(3, "/my-space/hit-parade"),
                Page(4, "/my-space/retrospective"),
                Page(5, "/discover"))
        };
        if (placement == "FeedRow")
            nav["feedRowTitle"] = isFrench ? "Accès rapide" : "Quick access";
        return nav;
    }

    private static Func<Stage, Task> Home(int? dot) => async stage =>
    {
        await stage.WaitAsync(3000);
        if (dot is { } index)
            await stage.ClickAsync(stage.Page.Locator(".home-hero__dot").Nth(index), 2500);
        await RestMouseAsync(stage);
    };

    private static async Task Movie(Stage stage)
    {
        await stage.GoToMediaAsync("Movie", "Big Buck Bunny", "/movies/");
        await RestMouseAsync(stage);
    }

    private static async Task Serie(Stage stage)
    {
        await stage.GoToMediaAsync("Serie", "Pioneer", "/series/");
        await RestMouseAsync(stage);
    }

    private static async Task Music(Stage stage)
    {
        await OpenPlayerAsync(stage);
        var bar = await BoxAsync(stage, ".fullscreen-player-seek");
        // Low enough to be on the waveform, high enough to be on a plain bar.
        await stage.Page.Mouse.ClickAsync(bar.X + bar.Width * 0.38f, bar.Y + (bar.Height < 60 ? 4 : 20));
        await stage.WaitAsync(2500);
        await RestMouseAsync(stage);
    }

    private static async Task RoundPlayer(Stage stage)
    {
        await OpenPlayerAsync(stage);
        var cover = await BoxAsync(stage, ".fullscreen-player-artwork img");
        const double angle = 143 * Math.PI / 180;
        var radius = cover.Width / 2 * 1.16;
        await stage.Page.Mouse.ClickAsync(
            (float)(cover.X + cover.Width / 2 + Math.Sin(angle) * radius),
            (float)(cover.Y + cover.Height / 2 - Math.Cos(angle) * radius));
        await stage.WaitAsync(2500);
        await RestMouseAsync(stage);
    }

    private static async Task OpenPlayerAsync(Stage stage)
    {
        await stage.GoToMediaAsync("MusicAlbum", "Goldberg", "/music/albums/");
        await stage.ClickAsync(stage.Page.Locator("button:visible", new() { HasText = stage.In("Tout lire", "Play all") }).First, 3000);
        await stage.ClickAsync(stage.Page.Locator(".mini-player-title").First, 4500);
    }

    private static async Task<LocatorBoundingBoxResult> BoxAsync(Stage stage, string selector) =>
        await stage.Page.Locator(selector).First.BoundingBoxAsync() ?? throw new DemoException($"{selector} is not on the page.");

    /// <summary>Away from the cards and the controls, which change under the pointer.</summary>
    private static async Task RestMouseAsync(Stage stage)
    {
        var size = stage.Page.ViewportSize!;
        if (size.Width > 600)
            await stage.Page.Mouse.MoveAsync(6, size.Height - 6);
        await stage.WaitAsync(500);
    }

    private static async Task Discover(Stage stage)
    {
        await stage.GoAsync("/discover", 0);
        await stage.Page.Locator(".external-title-card").First.WaitForAsync();
        await stage.WaitAsync(3000);
        await RestMouseAsync(stage);
    }

    private static async Task LinkChild(Stage stage)
    {
        // This page has no menu, so nothing of the app to wait for.
        await stage.Page.GotoAsync("/link?user_code=1234-5678-9012", new() { WaitUntil = WaitUntilState.DOMContentLoaded });
        await stage.ClickAsync(stage.Page.Locator(".link-device__account", new() { HasText = "Junior" }), 1500);
    }

    private static async Task CardMenu(Stage stage)
    {
        await stage.GoAsync("/", 3500);
        await stage.Page.EvaluateAsync("scrollTo(0, 420)");
        await stage.WaitAsync(900);
        await stage.Page.Locator(".media-card").Nth(1).ClickAsync(new() { Button = MouseButton.Right, Position = new() { X = 95, Y = 60 } });
        await stage.WaitAsync(900);
        await stage.RemoveEntriesAsync("Masquer pour un utilisateur", "Hide for user");
        // The next row would show through under the menu.
        await stage.Page.AddStyleTagAsync(new() { Content = "h1::after, h2::after, h3::after { display: none !important; }" });
        await stage.Page.EvaluateAsync("""
            title => {
              for (const e of document.querySelectorAll('h1, h2, h3, h4, span, a'))
                if (e.textContent.trim() === title) e.style.visibility = 'hidden';
            }
            """, stage.In("Musique pour vous", "Music for you"));
        await stage.WaitAsync(200);
    }

    private static async Task AvatarMenu(Stage stage)
    {
        await stage.GoAsync("/", 2500);
        await stage.ClickAsync(stage.Page.Locator("header button").Last);
        await stage.RemoveEntriesAsync("Demandes à traiter", "Requests to handle", "Administration");
        await stage.WaitAsync(200);
    }

    private static async Task Controls(Stage stage)
    {
        await stage.GoToMediaAsync("Movie", "Big Buck Bunny", "/movies/");
        await stage.Page.GetByText(new Regex(stage.In(@"^\s*(Lecture|Reprendre.*)\s*$", @"^\s*(Play|Resume.*)\s*$"))).Last.ClickAsync(new() { Force = true });
        await stage.WaitAsync(4000);
        await stage.Page.Locator(".video-controls-overlay [aria-label='Cast to device']").WaitForAsync(new() { State = WaitForSelectorState.Attached });

        // Somewhere in the middle of the bar, then the picture of the made-up film behind the controls.
        await stage.Page.Mouse.MoveAsync(600, 400);
        await stage.Page.Mouse.MoveAsync(760, 691);
        await stage.Page.Mouse.ClickAsync(760, 691);
        await stage.WaitAsync(1200);
        await stage.Page.EvaluateAsync("""
            source => document.querySelector('.video-controls-overlay').style.setProperty('background',
              `linear-gradient(transparent 45%, rgb(0 0 0 / .7)), url("${source}") center / cover`, 'important')
            """, Fiction.Url("back-signal"));
        await stage.Page.Mouse.MoveAsync(700, 500);
        await stage.WaitAsync(600);

        // Last: the player writes its own time again every second.
        await stage.Page.EvaluateAsync("""
            () => {
              const texts = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT), times = [];
              while (texts.nextNode())
                if (/^[\s\/]*\d+:\d\d[\s\/]*$/.test(texts.currentNode.data)) times.push(texts.currentNode);
              ['1:07:24', '1:52:20'].forEach((time, i) => times[i] && (times[i].data = times[i].data.replace(/\d+:\d\d/, time)));
            }
            """);
    }

    private static async Task Request(Stage stage)
    {
        await stage.GoAsync("/discover/series/k7-polar", 4500);
        await stage.ClickButtonAsync("Demander", "Request", 900);
        foreach (var season in new[] { 3, 4 })
            await stage.ClickAsync(stage.Page.GetByText($"{stage.In("Saison", "Season")} {season}").Last, 400);
    }

    private static async Task Requests(Stage stage)
    {
        await stage.GoAsync("/requests");
        await stage.ClickAsync(stage.Page.GetByText(stage.In("Station Boréale", "Station Borealis")).First, 1500);
    }

    private static async Task Stats(Stage stage)
    {
        await stage.GoAsync("/my-space/stats");
        await stage.ClickTextAsync("An", "Yr", 2500);
    }

    private static async Task NewLibrary(Stage stage)
    {
        await stage.GoAsync("/admin/libraries");
        await stage.ClickButtonAsync("Nouvelle bibliothèque", "New library", 1000);
        await stage.ClickAsync(stage.Page.GetByText(stage.In("Films et documentaires", "Movies and documentaries")), 500);
        await stage.ClickButtonAsync("Suivant", "Next");

        // The name, then the folder: the fields have no label the browser can follow.
        foreach (var (x, y, value) in new[] { (857, 282, stage.In("Films", "Movies")), (600, 602, "/media/movies") })
        {
            await stage.Page.Mouse.ClickAsync(x, y);
            await stage.Page.Keyboard.TypeAsync(value, new() { Delay = 20 });
            await stage.WaitAsync(300);
        }

        await stage.Page.Mouse.ClickAsync(700, 116);
        await stage.WaitAsync(700);
    }

    private static async Task Restriction(Stage stage)
    {
        await stage.GoAsync("/admin/users");
        await stage.ClickTextAsync("Sam", "Sam");
        await stage.ClickAsync(stage.Page.GetByText(stage.In("Restrictions de contenu", "Content restrictions")).Last, 900);
        await stage.Page.Locator("input[type=date]").FillAsync("2017-05-14");
        await stage.ClickAsync(stage.Page.Locator(".k7-dialog-paper [role=switch]").First, 1300);
    }

    [GeneratedRegex("<text.*?</text>", RegexOptions.Singleline)]
    private static partial Regex SvgText();
}
