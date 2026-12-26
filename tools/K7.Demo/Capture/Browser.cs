using Microsoft.Playwright;

namespace K7.Demo.Capture;

internal static class Browser
{
    /// <summary>Runs the work with a headless Chromium, downloaded by Playwright the first time.</summary>
    public static async Task UseAsync(Func<IBrowser, Task> work)
    {
        var exitCode = Microsoft.Playwright.Program.Main(["install", "chromium"]);
        if (exitCode != 0)
            throw new DemoException($"Playwright could not install Chromium (exit code {exitCode}).");

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync();
        await work(browser);
    }

    /// <summary>Opens a blank page of a fixed size, to draw an image from HTML.</summary>
    public static Task<IPage> NewCanvasAsync(this IBrowser browser, int width, int height) =>
        browser.NewPageAsync(new()
        {
            ViewportSize = new ViewportSize { Width = width, Height = height },
            DeviceScaleFactor = 1
        });

    public static async Task<string> RenderTemplateAsync(string name, IReadOnlyDictionary<string, string> values)
    {
        var html = await File.ReadAllTextAsync(RepoPaths.Template(name));
        return values.Aggregate(html, (current, value) => current.Replace("{{" + value.Key + "}}", value.Value));
    }

    public static string ToDataUrl(string path, string mimeType)
    {
        if (!File.Exists(path))
            throw new DemoException($"Missing {path}.");

        return $"data:{mimeType};base64,{Convert.ToBase64String(File.ReadAllBytes(path))}";
    }
}
