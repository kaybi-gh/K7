using K7.Demo.Capture;
using Microsoft.Playwright;

namespace K7.Demo.Site;

/// <summary>Part of the page to keep, in page pixels, and the width of the picture it makes.</summary>
internal sealed record Crop(int X, int Y, int Width, int Height, int OutputWidth);

/// <summary>One picture of the site.</summary>
internal sealed record SiteShot(string Name, CaptureProfile Profile, Crop Crop, Func<Stage, Task> Drive)
{
    /// <summary>Whether the made-up library replaces the media of the server.</summary>
    public bool IsFiction { get; init; }

    /// <summary>Answers to replace for this picture only.</summary>
    public Func<IBrowserContext, Fiction, Task>? Prepare { get; init; }

    /// <summary>No text on it: one file serves both languages.</summary>
    public bool IsWordless { get; init; }

    /// <summary>Whether the account is also open elsewhere, which gives the player a device to cast to.</summary>
    public bool HasOtherDevice { get; init; }

    public float Quality { get; init; } = 0.84f;
}
