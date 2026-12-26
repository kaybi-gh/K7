using System.CommandLine;
using K7.Demo;
using K7.Demo.Capture;
using Microsoft.Playwright;

var url = new Option<string?>("--url") { Description = "Server to capture, instead of the one of the config." };
var user = new Option<string?>("--user")
{
    Description = "Account to sign in with instead of the guest. Its password is read from K7_DEMO_PASSWORD."
};
var output = new Option<string?>("--output") { Description = "Folder to write to, instead of the one of the config." };
var files = new Option<string[]>("--files") { Description = "Only these captures.", AllowMultipleArgumentsPerToken = true };
var profiles = new Option<string[]>("--profiles") { Description = "Only these profiles.", AllowMultipleArgumentsPerToken = true };

var capture = new Command("capture", "Takes the captures of the README gallery.")
{
    url, user, output, files, profiles
};
capture.SetAction((parse, token) => RunAsync(async () =>
{
    var config = LoadConfig("screenshots.config.json", parse);
    await CaptureAsync(config, parse, token);
}));

var only = new Option<string?>("--only") { Description = "Rebuild one image from the existing captures." };
only.AcceptOnlyFromAmong("listing", "feature", "banner", "icon");
var play = new Command("play", "Takes the captures of the store listings and builds their images.")
{
    url, user, output, files, profiles, only
};
play.SetAction((parse, token) => RunAsync(async () =>
{
    var config = LoadConfig("playstore.config.json", parse);
    var part = parse.GetValue(only);
    if (part is null)
        await CaptureAsync(config, parse, token);

    await Browser.UseAsync(async browser =>
    {
        var builder = new PlayStoreBuilder(browser, config.OutputDir);
        if (part is null)
            builder.CheckCaptures(config);
        if (part is null or "icon")
            await builder.WriteIconAsync();
        if (part is null or "feature")
            await builder.WriteFeatureGraphicAsync();
        if (part is null or "banner")
            await builder.WriteTvBannerAsync();
        if (part is null or "listing" && config.Listing is not null)
            await builder.WriteListingAsync(config.Listing!);
    });
}));

var background = new Option<string>("--background")
{
    Description = "transparent, fade or solid.",
    DefaultValueFactory = _ => "transparent"
};
var padding = new Option<int>("--padding") { Description = "Margin around the devices.", DefaultValueFactory = _ => 32 };
var showcase = new Command("showcase", "Builds the image of the three devices from the existing captures.")
{
    output, background, padding
};
showcase.SetAction((parse, _) => RunAsync(() => Browser.UseAsync(browser => ShowcaseBuilder.BuildAsync(
    browser,
    Path.GetFullPath(parse.GetValue(output) ?? RepoPaths.Screenshots),
    parse.GetValue(background)!,
    parse.GetValue(padding)))));

return await new RootCommand("Screenshots of K7.")
{
    capture, play, showcase
}.Parse(args).InvokeAsync();

CaptureConfig LoadConfig(string file, ParseResult parse)
{
    var config = CaptureConfig.Load(Path.Combine(RepoPaths.Tool, file));
    return parse.GetValue(output) is { } folder ? config with { OutputDir = Path.GetFullPath(folder) } : config;
}

async Task CaptureAsync(CaptureConfig config, ParseResult parse, CancellationToken token)
{
    var options = new CaptureOptions
    {
        BaseUrl = parse.GetValue(url),
        Files = parse.GetValue(files) ?? [],
        Profiles = parse.GetValue(profiles) ?? []
    };

    if (parse.GetValue(user) is { } name)
    {
        var password = Environment.GetEnvironmentVariable("K7_DEMO_PASSWORD")
            ?? throw new DemoException("Set K7_DEMO_PASSWORD to the password of the account.");
        options = options with { Account = new DemoAccount(name, password) };
    }

    await TakeAsync(options);

    Task TakeAsync(CaptureOptions chosen) =>
        Browser.UseAsync(browser => new CaptureRunner(config, chosen).RunAsync(browser, token));
}

static async Task<int> RunAsync(Func<Task> work)
{
    try
    {
        await work();
        return 0;
    }
    catch (OperationCanceledException)
    {
        return 130;
    }
    catch (Exception ex) when (ex is DemoException or HttpRequestException or PlaywrightException or TimeoutException)
    {
        Console.Error.WriteLine($"ERROR {ex.Message}");
        return 1;
    }
}
