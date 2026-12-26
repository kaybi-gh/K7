using System.Diagnostics;
using K7.Demo.Capture;
using Microsoft.Playwright;

namespace K7.Demo.Site;

/// <summary>Takes the pictures of the website and of the documentation, in both languages.</summary>
internal sealed class SiteCapturer(IBrowser browser, DemoAccount account, string outputDir)
{
    private const int Workers = 6;

    // Drawings shown as they are on the landing page, and their size there.
    private static readonly (string Picture, string File, int Width, int Height)[] _drawings =
    [
        .. new[] { "signal", "road", "fifth", "cat", "penguin", "dragon", "robot", "pumpkin", "hotel" }
            .Select(key => ($"poster-{key}", $"film-{key}", 240, 360)),
        .. new[] { "waves", "jazz", "pop" }.Select(key => ($"cover-{key}", $"cover-{key}", 300, 300)),
        ("back-road", "back-road", 1280, 720), ("back-polar", "back-polar", 640, 360), ("back-tea", "back-tea", 640, 360)
    ];

    public async Task RunAsync(IReadOnlyList<string> names, CancellationToken cancellationToken = default)
    {
        var shots = SiteShots.All.Where(shot => names.Count == 0 || names.Contains(shot.Name)).ToList();
        if (shots.Count == 0)
            throw new DemoException($"No such picture. Known: {string.Join(", ", SiteShots.All.Select(shot => shot.Name))}.");

        Directory.CreateDirectory(outputDir);
        var work = shots.SelectMany(shot => (shot.IsWordless ? ["en"] : new[] { "fr", "en" }).Select(language => (shot, language)));
        var failed = 0;
        await Parallel.ForEachAsync(work, new ParallelOptions { MaxDegreeOfParallelism = Workers, CancellationToken = cancellationToken }, async (item, _) =>
        {
            var file = item.shot.IsWordless ? item.shot.Name : $"{item.shot.Name}-{item.language}";
            var watch = Stopwatch.StartNew();
            try
            {
                await TakeAsync(item.shot, item.language, Path.Combine(outputDir, $"{file}.jpg"));
                Console.WriteLine($"  {file} ({watch.Elapsed.TotalSeconds:0} s)");
            }
            catch (Exception ex) when (ex is PlaywrightException or TimeoutException or DemoException)
            {
                Interlocked.Increment(ref failed);
                Console.Error.WriteLine($"  FAILED {file}: {ex.Message.Split('\n')[0]}");
            }
        });

        // The old picture stays where a new one could not be taken.
        if (failed > 0)
            throw new DemoException($"{failed} pictures were not taken.");
    }

    /// <summary>Turns the drawings into the posters and covers of the landing page.</summary>
    public static async Task DrawAsync(IBrowser browser, string folder)
    {
        Directory.CreateDirectory(folder);
        await using var canvas = await PictureCanvas.OpenAsync(browser);
        var french = new Fiction("fr");
        var english = new Fiction("en");
        foreach (var (picture, file, width, height) in _drawings)
        {
            var (first, second) = (french.Svg(picture), english.Svg(picture));
            if (first == second)
            {
                await canvas.DrawAsync(first, width, height, Path.Combine(folder, $"{file}.jpg"));
                continue;
            }

            await canvas.DrawAsync(first, width, height, Path.Combine(folder, $"{file}-fr.jpg"));
            await canvas.DrawAsync(second, width, height, Path.Combine(folder, $"{file}-en.jpg"));
        }

        Console.WriteLine($"DRAWINGS {folder}");
    }

    private async Task TakeAsync(SiteShot shot, string language, string file)
    {
        var url = Local.LocalServer.Url.ToString().TrimEnd('/');
        var profile = shot.Profile;
        await using var context = await browser.NewContextAsync(new()
        {
            BaseURL = url,
            ColorScheme = ColorScheme.Dark,
            Locale = language == "fr" ? "fr-FR" : "en-US",
            ViewportSize = new ViewportSize { Width = profile.Viewport.Width, Height = profile.Viewport.Height },
            DeviceScaleFactor = profile.DeviceScaleFactor,
            IsMobile = profile.IsMobile,
            HasTouch = profile.IsMobile,
            UserAgent = profile.UserAgent,
            // The worker of the app would answer before the replaced data does.
            ServiceWorkers = ServiceWorkerPolicy.Block,
            BypassCSP = true,
            IgnoreHTTPSErrors = true
        });
        context.SetDefaultTimeout(30_000);
        await CaptureRunner.SetUpAsync(context, profile with { Culture = language }, url);

        // The requests seeded for the administrator would put a number on every avatar.
        await context.RouteAsync("**/api/users/me/media-requests/news*", route => route.JsonAsync(new System.Text.Json.Nodes.JsonObject()));
        var fiction = new Fiction(language);
        await fiction.ServeDrawingsAsync(context);
        if (shot.IsFiction)
            await fiction.InstallAsync(context);
        if (shot.Prepare is not null)
            await shot.Prepare(context, fiction);

        await using var other = shot.HasOtherDevice
            ? await browser.NewContextAsync(new() { BaseURL = url, IgnoreHTTPSErrors = true })
            : null;
        if (other is not null)
            await SignInAsync(other, language);

        var stage = await SignInAsync(context, language);
        await shot.Drive(stage);
        var image = await stage.Page.ScreenshotAsync();
        await using var canvas = await PictureCanvas.OpenAsync(browser);
        await canvas.CropAsync(image, shot.Crop, profile.Viewport.Width, shot.Quality, file);
    }

    private async Task<Stage> SignInAsync(IBrowserContext context, string language)
    {
        var page = await context.NewPageAsync();
        var stage = new Stage(page, language);
        await page.GotoAsync("/sign-in", new() { WaitUntil = WaitUntilState.NetworkIdle, Timeout = 60_000 });
        await page.Locator("input[autocomplete='username']").FillAsync(account.Username);
        await page.Locator("input[autocomplete='current-password']").FillAsync(account.Password);
        await page.Locator("form button[type='submit']").First.ClickAsync();
        await page.WaitForURLAsync(address => !address.Contains("/sign-in"));
        await stage.WaitForAppAsync();
        await stage.WaitAsync(1500);
        return stage;
    }
}
