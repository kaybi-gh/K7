using Microsoft.Playwright;

namespace K7.Demo.Capture;

/// <summary>Builds devices.png: a TV, a laptop and a phone around the pictures of the site.</summary>
internal static class ShowcaseBuilder
{
    public static async Task BuildAsync(IBrowser browser, string folder, string background, int padding)
    {
        var backgroundCss = background switch
        {
            "transparent" => "background: transparent;",
            "solid" => "background: #10141b;",
            "fade" => """
                background: transparent;
                      background-image: radial-gradient(
                        ellipse 88% 78% at 50% 58%,
                        rgba(16, 20, 27, 0.42) 0%,
                        rgba(16, 20, 27, 0.1) 48%,
                        transparent 76%
                      );
                """,
            _ => throw new DemoException($"Unknown background \"{background}\": transparent, fade or solid.")
        };

        var values = new Dictionary<string, string>
        {
            ["padding"] = $"{padding}",
            ["background"] = backgroundCss
        };
        foreach (var (device, file, aspect) in new[]
                 {
                     ("tv", "tv-home-en.jpg", "16 / 9"),
                     ("desktop", "look-movie-1-en.jpg", "16 / 9"),
                     ("mobile", "phone-movies-en.jpg", "412 / 915")
                 })
        {
            var path = Path.Combine(folder, file);
            values[device] = Browser.ToDataUrl(path, "image/jpeg");
            values[device + "Aspect"] = aspect;
        }

        var page = await browser.NewCanvasAsync(2400, 900);
        await page.SetContentAsync(await Browser.RenderTemplateAsync("showcase.html", values));
        await page.WaitForTimeoutAsync(300);

        // Left, top, right and bottom of the three devices together.
        var box = await page.EvaluateAsync<float[]>("""
            () => {
              const boxes = [...document.querySelectorAll('.device')].map(e => e.getBoundingClientRect());
              return [
                Math.min(...boxes.map(b => b.left)), Math.min(...boxes.map(b => b.top)),
                Math.max(...boxes.map(b => b.right)), Math.max(...boxes.map(b => b.bottom))
              ];
            }
            """);
        var output = Path.Combine(folder, "devices.png");
        await page.ScreenshotAsync(new()
        {
            Path = output,
            OmitBackground = background != "solid",
            Clip = new Clip
            {
                X = Math.Max(0, MathF.Floor(box[0] - padding)),
                Y = Math.Max(0, MathF.Floor(box[1] - padding)),
                Width = MathF.Ceiling(box[2] - box[0] + padding * 2),
                Height = MathF.Ceiling(box[3] - box[1] + padding * 2)
            }
        });
        await page.CloseAsync();
        Console.WriteLine($"SHOWCASE {output}");
    }
}
