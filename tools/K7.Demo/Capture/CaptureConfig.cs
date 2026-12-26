using System.Text.Json;

namespace K7.Demo.Capture;

/// <summary>What to capture, read from screenshots.config.json or playstore.config.json.</summary>
internal sealed record CaptureConfig
{
    private static readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web);

    public required string BaseUrl { get; init; }
    public required string OutputDir { get; init; }
    public string ColorScheme { get; init; } = "dark";
    public int SettleMs { get; init; } = 2500;
    public string DefaultProfile { get; init; } = "desktop";
    public Dictionary<string, CaptureProfile> Profiles { get; init; } = [];

    /// <summary>Series the account of the local server does not see, such as the ones a store may refuse.</summary>
    public List<string> HiddenSeries { get; init; } = [];

    public List<CaptureEntry> Captures { get; init; } = [];
    public ListingConfig? Listing { get; init; }

    public static CaptureConfig Load(string path)
    {
        if (!File.Exists(path))
            throw new DemoException($"Config not found: {path}");

        var config = JsonSerializer.Deserialize<CaptureConfig>(File.ReadAllText(path), _jsonOptions)
            ?? throw new DemoException($"Empty config: {path}");
        var folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        return config with { OutputDir = Path.GetFullPath(config.OutputDir, folder) };
    }
}

internal sealed record CaptureViewport(int Width, int Height);

internal sealed record CaptureProfile
{
    public required CaptureViewport Viewport { get; init; }
    public float? DeviceScaleFactor { get; init; }
    public bool IsMobile { get; init; }
    public string? UserAgent { get; init; }

    /// <summary>"tv" shows the couch layout.</summary>
    public string? Platform { get; init; }

    /// <summary>Language of the UI, as its short code: a full one such as fr-FR reloads the app without end.</summary>
    public string? Culture { get; init; }

    public string Locale { get; init; } = "en-US";
}

internal sealed record CaptureEntry
{
    public required string File { get; init; }
    public string? Path { get; init; }
    public CaptureResolve? Resolve { get; init; }
    public string? Profile { get; init; }

    /// <summary>A failure skips this capture instead of stopping the run.</summary>
    public bool Optional { get; init; }

    /// <summary>Needs an administrator account: left out when captured as a guest.</summary>
    public bool Admin { get; init; }

    public string? WaitFor { get; init; }

    /// <summary>Selectors clicked in order, to reach a state with no URL of its own.</summary>
    public List<string> Clicks { get; init; } = [];

    /// <summary>Keys pressed after the clicks, as a remote would.</summary>
    public List<string> Keys { get; init; } = [];
}

internal sealed record CaptureResolve
{
    public string? Search { get; init; }
    public string? Kind { get; init; }
    public string? Category { get; init; }
}

internal sealed record ListingSet
{
    public int Width { get; init; }
    public int Height { get; init; }
    public List<string> Shots { get; init; } = [];
}

internal sealed record ListingConfig
{
    public int Width { get; init; }
    public int Height { get; init; }
    public List<string> Shots { get; init; } = [];
    public ListingSet? Tv { get; init; }
    public Dictionary<string, ListingLocale> Locales { get; init; } = [];
}

internal sealed record ListingLocale
{
    public required string SourceDir { get; init; }

    /// <summary>Title then subtitle of each shot.</summary>
    public Dictionary<string, string[]> Captions { get; init; } = [];

    /// <summary>Replaces some of <see cref="Captions"/> on the TV shots.</summary>
    public Dictionary<string, string[]> TvCaptions { get; init; } = [];
}
