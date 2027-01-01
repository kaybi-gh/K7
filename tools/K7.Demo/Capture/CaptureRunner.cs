using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using K7.Demo.Site;
using Microsoft.Playwright;

namespace K7.Demo.Capture;

internal sealed record CaptureOptions
{
    public string? BaseUrl { get; init; }
    public string? OutputDir { get; init; }
    public IReadOnlyList<string> Files { get; init; } = [];
    public IReadOnlyList<string> Profiles { get; init; } = [];

    /// <summary>Null captures as a guest.</summary>
    public DemoAccount? Account { get; init; }
}

internal sealed record DemoAccount(string Username, string Password);

/// <summary>Takes the captures of a config from a K7 server, one browser context per profile.</summary>
internal sealed class CaptureRunner
{
    private const int LoadTimeoutMs = 120_000;
    private const int WaitTimeoutMs = 60_000;

    private static readonly Regex _guestButton =
        new("continue as guest|continuer en tant qu'invit\u00e9", RegexOptions.IgnoreCase);

    // Makes the app believe it runs on this platform, before its own scripts read it.
    private const string PlatformScript = """
        (() => {
          const platformType = '{{platform}}';
          const install = () => {
            if (platformType === 'tv') {
              document.documentElement?.classList.add('platform-tv');
            }
            const original = window.getParsedUserAgent;
            if (typeof original !== 'function' || original.__k7Screenshot) {
              return;
            }
            const wrapped = () => ({ ...original(), PlatformType: platformType });
            wrapped.__k7Screenshot = true;
            window.getParsedUserAgent = wrapped;
          };
          document.addEventListener('DOMContentLoaded', install);
          window.addEventListener('load', install);
          let attempts = 0;
          const timer = setInterval(() => {
            install();
            if (window.getParsedUserAgent?.__k7Screenshot || ++attempts > 400) {
              clearInterval(timer);
            }
          }, 50);
        })();
        """;

    private readonly CaptureConfig _config;
    private readonly CaptureOptions _options;
    private readonly string _baseUrl;
    private readonly string _outputDir;

    public CaptureRunner(CaptureConfig config, CaptureOptions options)
    {
        _config = config;
        _options = options;
        _baseUrl = (options.BaseUrl ?? config.BaseUrl).TrimEnd('/');
        _outputDir = options.OutputDir ?? config.OutputDir;
    }

    private bool IsLocal => new Uri(_baseUrl).IsLoopback;

    /// <summary>Gives a browser the platform and the language of a profile.</summary>
    public static async Task SetUpAsync(IBrowserContext context, CaptureProfile profile, string baseUrl)
    {
        if (profile.Platform is not null)
            await context.AddInitScriptAsync(PlatformScript.Replace("{{platform}}", profile.Platform));

        // The app takes its language from this key and the server prerender from the cookie.
        if (profile.Culture is not null)
        {
            await context.AddCookiesAsync(
            [
                new Cookie
                {
                    Name = ".AspNetCore.Culture",
                    Value = $"c={profile.Culture}|uic={profile.Culture}",
                    Url = baseUrl
                }
            ]);
            await context.AddInitScriptAsync($"window.localStorage.setItem('BlazorCulture', '{profile.Culture}');");
        }
    }

    public async Task RunAsync(IBrowser browser, CancellationToken cancellationToken = default)
    {
        var groups = _config.Captures
            .Where(e => _options.Files.Count == 0 || _options.Files.Contains(e.File))
            .Where(e => !e.Admin || _options.Account is not null)
            .GroupBy(e => e.Profile ?? _config.DefaultProfile)
            .Where(g => _options.Profiles.Count == 0 || _options.Profiles.Contains(g.Key))
            .ToList();
        if (groups.Count == 0)
            throw new DemoException("No capture matches the files and profiles asked for.");

        var signedInAs = _options.Account?.Username ?? "guest";
        Console.WriteLine($"CAPTURE {_baseUrl} as {signedInAs} -> {_outputDir}");

        if (_options.Account is null)
            await EnsureGuestEnabledAsync(cancellationToken);

        foreach (var group in groups)
        {
            if (!_config.Profiles.TryGetValue(group.Key, out var profile))
                throw new DemoException($"Unknown profile \"{group.Key}\".");

            Console.WriteLine($"PROFILE {group.Key}");
            await RunProfileAsync(browser, profile, group, cancellationToken);
        }
    }

    private async Task RunProfileAsync(
        IBrowser browser, CaptureProfile profile, IEnumerable<CaptureEntry> entries, CancellationToken cancellationToken)
    {
        await using var context = await browser.NewContextAsync(new BrowserNewContextOptions
        {
            ColorScheme = _config.ColorScheme == "light" ? ColorScheme.Light : ColorScheme.Dark,
            Locale = profile.Locale,
            ViewportSize = new ViewportSize { Width = profile.Viewport.Width, Height = profile.Viewport.Height },
            DeviceScaleFactor = profile.DeviceScaleFactor,
            IsMobile = profile.IsMobile,
            HasTouch = profile.IsMobile,
            UserAgent = profile.UserAgent,
            // The development certificate of a local server.
            IgnoreHTTPSErrors = IsLocal
        });

        await SetUpAsync(context, profile, _baseUrl);
        if (IsLocal)
            await context.RouteAsync("**/preferences/home-layout", route => route.EditAsync(layout => ShowcaseHome(layout, profile.Culture == "fr")));
        var page = await context.NewPageAsync();
        await SignInAsync(page);

        var resolved = new Dictionary<CaptureResolve, string>();
        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await CaptureAsync(page, entry, resolved);
            }
            catch (Exception ex) when (entry.Optional && ex is (PlaywrightException or TimeoutException or DemoException))
            {
                Console.WriteLine($"  SKIPPED {entry.File}: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// The home page of the listings: a banner, then what is new. The few media of the local server
    /// leave the personal rows half empty.
    /// </summary>
    private static void ShowcaseHome(JsonNode layout, bool isFrench)
    {
        var rows = layout["rows"]!.AsArray();
        var order = 1;
        foreach (var row in rows.OfType<JsonObject>())
        {
            var title = (string?)row["title"] ?? "";
            row["isVisible"] = title.StartsWith("NewlyAddedIn|", StringComparison.Ordinal);
            row["order"] = order++;
            if (isFrench)
                row["title"] = title.Replace("|Movies", "|Films").Replace("|TV Shows", "|S\u00e9ries").Replace("|Series", "|S\u00e9ries").Replace("|Music", "|Musique");
        }

        rows.Insert(0, new JsonObject
        {
            ["id"] = "f1c7b000-0000-4000-8000-000000000001",
            ["title"] = isFrench ? "\u00c0 la une" : "Showcase",
            ["displayType"] = "FeaturedBleed",
            ["mediaTypes"] = new JsonArray("Movie", "Serie"),
            ["orderBy"] = new JsonArray("CreatedDesc"),
            ["pageSize"] = 20,
            ["autoAdvanceSeconds"] = 60,
            ["continueWatching"] = false,
            ["isVisible"] = true,
            ["order"] = 0
        });
    }

    private async Task EnsureGuestEnabledAsync(CancellationToken cancellationToken)
    {
        using var client = new HttpClient();
        var info = await client.GetFromJsonAsync<JsonElement>($"{_baseUrl}/api/server-info", cancellationToken);
        if (!info.TryGetProperty("guestEnabled", out var enabled) || enabled.ValueKind != JsonValueKind.True)
        {
            throw new DemoException(
                $"Guest login is disabled on {_baseUrl}. Activate the Guest user in Admin -> Users, or sign in with --user.");
        }
    }

    private async Task SignInAsync(IPage page)
    {
        if (_options.Account is { } account)
        {
            await GotoAsync(page, "/sign-in", WaitUntilState.NetworkIdle);
            await page.Locator("input[autocomplete='username']").FillAsync(account.Username);
            await page.Locator("input[autocomplete='current-password']").FillAsync(account.Password);
            await page.Locator("form button[type='submit']").First.ClickAsync();
            try
            {
                await page.WaitForURLAsync(url => !url.Contains("/sign-in"), new() { Timeout = WaitTimeoutMs });
            }
            catch (TimeoutException)
            {
                throw new DemoException($"{account.Username} could not sign in on {_baseUrl}.");
            }
        }
        else
        {
            await GotoAsync(page, "/welcome", WaitUntilState.NetworkIdle);
            var guest = page.GetByRole(AriaRole.Button, new() { NameRegex = _guestButton });
            await guest.ClickAsync(new() { Timeout = WaitTimeoutMs });
        }

        await WaitForAppAsync(page);
    }

    private async Task CaptureAsync(IPage page, CaptureEntry entry, Dictionary<CaptureResolve, string> resolved)
    {
        var path = entry.Path;
        if (entry.Resolve is { } resolve && !resolved.TryGetValue(resolve, out path))
            resolved[resolve] = path = await ResolveAsync(page, resolve);
        if (path is null)
            throw new DemoException($"{entry.File} has neither path nor resolve.");

        Console.WriteLine($"  {entry.File} <- {path}");
        await GotoAsync(page, path, WaitUntilState.DOMContentLoaded);
        await WaitForEntryAsync(page, entry);
        await SettleAsync(page);

        foreach (var selector in entry.Clicks)
        {
            await page.Locator(selector).First.ClickAsync(new() { Timeout = WaitTimeoutMs });
            await SettleAsync(page);
        }

        foreach (var key in entry.Keys)
        {
            await page.Keyboard.PressAsync(key);
            await page.WaitForTimeoutAsync(400);
        }

        if (entry.Keys.Count > 0)
            await SettleAsync(page);

        var image = await page.ScreenshotAsync();
        var output = Path.Combine(_outputDir, entry.File);
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        await File.WriteAllBytesAsync(output, image);
    }

    private async Task WaitForEntryAsync(IPage page, CaptureEntry entry)
    {
        if (entry.WaitFor is not { } waitFor)
        {
            await WaitForAppAsync(page);
            return;
        }

        const string textPrefix = "text=";
        var target = waitFor.StartsWith(textPrefix, StringComparison.Ordinal)
            ? page.GetByText(waitFor[textPrefix.Length..])
            : page.Locator(waitFor);
        try
        {
            // Menus hold hidden buttons that match too, often before the one of the page.
            await target.Filter(new() { Visible = true }).First.WaitForAsync(new() { Timeout = WaitTimeoutMs });
        }
        catch (TimeoutException)
        {
            Console.WriteLine($"  WARNING never appeared: {waitFor}");
        }
    }

    private async Task<string> ResolveAsync(IPage page, CaptureResolve resolve)
    {
        if (resolve.Category is { } category)
        {
            await GotoAsync(page, "/explore", WaitUntilState.DOMContentLoaded);
            await WaitForAppAsync(page);
            await page.GetByRole(AriaRole.Button, new() { NameRegex = new Regex(category, RegexOptions.IgnoreCase) })
                .First.ClickAsync(new() { Timeout = WaitTimeoutMs });
            await SettleAsync(page);
            return new Uri(page.Url).PathAndQuery;
        }

        if (resolve is not { Search: { } search, Kind: { } kind })
            throw new DemoException("A resolve needs a category, or a search and a kind.");

        var (mediaType, route) = kind switch
        {
            "movie" => ("Movie", "/movies/"),
            "series" => ("Serie", "/series/"),
            "album" => ("MusicAlbum", "/music/albums/"),
            _ => throw new DemoException($"Unknown kind \"{kind}\".")
        };
        var response = await page.APIRequest.GetAsync(
            $"{_baseUrl}/api/medias?PageNumber=1&PageSize=25&MediaTypes={mediaType}&SearchText={Uri.EscapeDataString(search)}");
        if (!response.Ok)
            throw new DemoException($"The search for \"{search}\" answered {response.Status}.");

        var payload = await response.JsonAsync();
        var match = payload?.GetProperty("items").EnumerateArray()
            .Select(item => (Id: item.GetProperty("id").GetString(), Title: item.GetProperty("title").GetString() ?? ""))
            .OrderBy(item => item.Title.Equals(search, StringComparison.OrdinalIgnoreCase) ? 0
                : item.Title.Contains(search, StringComparison.OrdinalIgnoreCase) ? 1 : 2)
            .FirstOrDefault();
        return match?.Id is { } id ? route + id : throw new DemoException($"No {kind} found for \"{search}\".");
    }

    private Task<IResponse?> GotoAsync(IPage page, string path, WaitUntilState waitUntil) =>
        page.GotoAsync(_baseUrl + path, new() { WaitUntil = waitUntil, Timeout = LoadTimeoutMs });

    private async Task WaitForAppAsync(IPage page)
    {
        await page.Locator("a[href='/explore']").First.WaitForAsync(new() { Timeout = LoadTimeoutMs });
        await SettleAsync(page);
    }

    private Task SettleAsync(IPage page) => page.WaitForTimeoutAsync(_config.SettleMs);
}
