using System.Net;
using Microsoft.Playwright;

namespace K7.Demo.Capture;

/// <summary>Builds the images of the store listings from the captures of playstore.config.json.</summary>
internal sealed class PlayStoreBuilder(IBrowser browser, string outputDir)
{
    private static readonly string _branding = Path.Combine(RepoPaths.Root, "branding");

    // Reads an image back as raw pixels, drawn at the center of a canvas.
    private const string ReadPixelsScript = """
        async ({ source, width, height, drawWidth, drawHeight, fill }) => {
          const image = new Image();
          image.src = source;
          await image.decode();
          const canvas = document.createElement('canvas');
          canvas.width = width;
          canvas.height = height;
          const context = canvas.getContext('2d', { willReadFrequently: true });
          if (fill) {
            context.fillStyle = fill;
            context.fillRect(0, 0, width, height);
          }
          context.drawImage(
            image, Math.round((width - drawWidth) / 2), Math.round((height - drawHeight) / 2), drawWidth, drawHeight);
          const pixels = new Uint8Array(context.getImageData(0, 0, width, height).data.buffer);
          const url = await new Promise(resolve => {
            const reader = new FileReader();
            reader.onload = () => resolve(reader.result);
            reader.readAsDataURL(new Blob([pixels]));
          });
          return url.slice(url.indexOf(',') + 1);
        }
        """;

    // The caption block above, the framed device screen below.
    private static readonly Dictionary<string, Dictionary<string, string>> _layouts = new()
    {
        ["phone"] = new()
        {
            ["padTop"] = "40",
            ["captionHeight"] = "440",
            ["captionPad"] = "80",
            ["symbolWidth"] = "76",
            ["symbolHeight"] = "56",
            ["symbolGap"] = "36",
            ["titleSize"] = "72",
            ["subtitleSize"] = "38",
            ["subtitleGap"] = "24",
            ["screenGap"] = "56",
            ["screenWidth"] = "800",
            ["screenHeight"] = "1422",
            ["radius"] = "64",
            ["border"] = "14",
            ["position"] = "top"
        },
        ["tv"] = new()
        {
            ["padTop"] = "36",
            ["captionHeight"] = "260",
            ["captionPad"] = "160",
            ["symbolWidth"] = "54",
            ["symbolHeight"] = "40",
            ["symbolGap"] = "22",
            ["titleSize"] = "60",
            ["subtitleSize"] = "30",
            ["subtitleGap"] = "14",
            ["screenGap"] = "24",
            ["screenWidth"] = "1280",
            ["screenHeight"] = "720",
            ["radius"] = "22",
            ["border"] = "10",
            ["position"] = "center"
        }
    };

    /// <summary>Stops when a capture has a size the store refuses.</summary>
    public void CheckCaptures(CaptureConfig config)
    {
        foreach (var file in config.Captures.Select(c => c.File))
        {
            var path = Path.Combine(outputDir, file);
            if (!File.Exists(path))
            {
                Console.WriteLine($"MISSING {file}");
                continue;
            }

            var image = Png.Read(path);
            var accepted = Path.GetFileName(file).StartsWith("tv-", StringComparison.Ordinal)
                ? image is { Width: 1920, Height: 1080, ColorType: Png.Rgb }
                : image.Width >= 320 && image.Height <= 3840 && image.Height <= image.Width * 2;
            if (!accepted)
                throw new DemoException($"{file} is refused by the store: {image}");
        }
    }

    public async Task WriteIconAsync()
    {
        const int size = 512;
        var source = Browser.ToDataUrl(Path.Combine(_branding, "icon.png"), "image/png");
        await WriteAsync("icon.png", source, size, size, size, size, fill: null, Png.Rgba);
    }

    public async Task WriteTvBannerAsync() =>
        await WriteAsync("tv-banner.png", Logo(), 1280, 720, 512, 280, "#0d0907", Png.Rgb);

    /// <summary>The logo beside a TV (home) and a phone (music player) in front of it.</summary>
    public async Task WriteFeatureGraphicAsync()
    {
        const int width = 1024;
        const int height = 500;
        var html = await Browser.RenderTemplateAsync("feature.html", new Dictionary<string, string>
        {
            ["width"] = $"{width}",
            ["height"] = $"{height}",
            ["logo"] = Logo(),
            ["tv"] = Browser.ToDataUrl(Path.Combine(outputDir, "tv-home.png"), "image/png"),
            ["phone"] = Browser.ToDataUrl(Path.Combine(outputDir, "phone-music.png"), "image/png")
        });
        var page = await browser.NewCanvasAsync(width, height);
        await page.SetContentAsync(html);
        var shot = await page.ScreenshotAsync();
        await page.CloseAsync();

        var source = $"data:image/png;base64,{Convert.ToBase64String(shot)}";
        await WriteAsync("feature-graphic.png", source, width, height, width, height, fill: null, Png.Rgb);
    }

    /// <summary>A caption over each raw capture, one set per language and form factor.</summary>
    public async Task WriteListingAsync(ListingConfig listing)
    {
        await WriteListingSetAsync("phone", listing.Width, listing.Height, listing.Shots, listing.Locales);
        if (listing.Tv is { } tv)
            await WriteListingSetAsync("tv", tv.Width, tv.Height, tv.Shots, listing.Locales);
    }

    private async Task WriteListingSetAsync(
        string kind, int width, int height, List<string> shots, Dictionary<string, ListingLocale> locales)
    {
        var values = new Dictionary<string, string>(_layouts[kind])
        {
            ["width"] = $"{width}",
            ["height"] = $"{height}",
            ["fonts"] = FontFace("Epilogue", 900, "epilogue/files/epilogue-latin-900-normal.woff2")
                + FontFace("Manrope", 500, "manrope/files/manrope-latin-500-normal.woff2"),
            ["symbol"] = Browser.ToDataUrl(Path.Combine(_branding, "symbol.svg"), "image/svg+xml")
        };
        var page = await browser.NewCanvasAsync(width, height);

        foreach (var (name, locale) in locales)
        {
            var folder = Path.Combine(outputDir, "listing", name);
            Directory.CreateDirectory(folder);

            foreach (var (index, shot) in shots.Index())
            {
                var source = Path.Combine(outputDir, locale.SourceDir, $"{kind}-{shot}.png");
                if (!File.Exists(source))
                {
                    Console.WriteLine($"MISSING {source}");
                    continue;
                }

                var caption = kind == "tv" && locale.TvCaptions.TryGetValue(shot, out var tvCaption)
                    ? tvCaption
                    : locale.Captions[shot];
                values["title"] = WebUtility.HtmlEncode(caption[0]);
                values["subtitle"] = WebUtility.HtmlEncode(caption[1]);
                values["source"] = Browser.ToDataUrl(source, "image/png");
                await page.SetContentAsync(await Browser.RenderTemplateAsync("listing.html", values));
                await page.EvaluateAsync("async () => { await document.fonts.ready; }");

                // JPEG carries no alpha channel, which Google Play rejects on screenshots.
                var output = Path.Combine(folder, $"{kind}-{index + 1:00}-{shot}.jpg");
                await page.ScreenshotAsync(new() { Path = output, Type = ScreenshotType.Jpeg, Quality = 92 });
                Console.WriteLine($"LISTING {output}");
            }
        }

        await page.CloseAsync();
    }

    private async Task WriteAsync(
        string file, string source, int width, int height, int drawWidth, int drawHeight, string? fill, byte colorType)
    {
        var page = await browser.NewCanvasAsync(width, height);
        var pixels = await page.EvaluateAsync<string>(
            ReadPixelsScript, new { source, width, height, drawWidth, drawHeight, fill });
        await page.CloseAsync();

        var output = Path.Combine(outputDir, file);
        Directory.CreateDirectory(outputDir);
        Png.Write(output, width, height, Convert.FromBase64String(pixels), colorType);
        Console.WriteLine($"IMAGE {output}");
    }

    private static string Logo() => Browser.ToDataUrl(Path.Combine(_branding, "logo.svg"), "image/svg+xml");

    private static string FontFace(string family, int weight, string file)
    {
        var path = Path.Combine(RepoPaths.Root, "src/Clients/Shared/UI/wwwroot/lib/fonts", file);
        return File.Exists(path)
            ? $"@font-face {{ font-family: '{family}'; font-weight: {weight}; src: url('{Browser.ToDataUrl(path, "font/woff2")}') format('woff2'); }}\n"
            : "";
    }
}
