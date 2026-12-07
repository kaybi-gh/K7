using K7.Shared.Dtos.Discovery;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Discovery;

/// <summary>
/// Edits which titles the suggestions and the Browse view of Discover keep. The same editor
/// serves the personal settings and the default of the server; the page that hosts it saves.
/// </summary>
public partial class DiscoveryContentEditor
{
    private const string AnyRegion = "";

    /// <summary>The original languages offered, as ISO 639-1 codes. Each has a name in the texts.</summary>
    public static IReadOnlyList<string> Languages { get; } =
    [
        "fr", "en", "es", "de", "it", "pt", "nl", "sv", "da", "no", "fi", "pl", "ru", "tr", "ja", "ko", "zh", "hi", "ar"
    ];

    // The flag shown next to a language: the country most tied to it.
    private static readonly Dictionary<string, string> _languageFlags = new()
    {
        ["fr"] = "fr",
        ["en"] = "gb",
        ["es"] = "es",
        ["de"] = "de",
        ["it"] = "it",
        ["pt"] = "pt",
        ["nl"] = "nl",
        ["sv"] = "se",
        ["da"] = "dk",
        ["no"] = "no",
        ["fi"] = "fi",
        ["pl"] = "pl",
        ["ru"] = "ru",
        ["tr"] = "tr",
        ["ja"] = "jp",
        ["ko"] = "kr",
        ["zh"] = "cn",
        ["hi"] = "in",
        ["ar"] = "sa"
    };

    /// <summary>The countries offered, as ISO 3166-1 codes. Each has a name in the texts.</summary>
    public static IReadOnlyList<string> Regions { get; } =
    [
        "FR", "BE", "CH", "CA", "US", "GB", "DE", "ES", "IT", "PT", "NL", "JP", "KR", "AU"
    ];

    /// <summary>The choices. The editor changes them in place.</summary>
    [Parameter, EditorRequired] public DiscoveryPreferencesDto Preferences { get; set; } = new();

    [Parameter] public bool Disabled { get; set; }

    [Parameter] public EventCallback OnChanged { get; set; }

    // A code saved from elsewhere stays shown, so it can be taken out.
    private IEnumerable<string> ShownLanguages => Languages.Concat(Preferences.Languages.Except(Languages));

    private IEnumerable<string> ShownRegions =>
        Preferences.Region is { } region && !Regions.Contains(region) ? Regions.Append(region) : Regions;

    private string LanguageName(string code) =>
        Languages.Contains(code) ? L[$"Language_{code}"] : code.ToUpperInvariant();

    private string RegionName(string code) => Regions.Contains(code) ? L[$"Region_{code}"] : code;

    private static string? LanguageFlag(string code) => _languageFlags.GetValueOrDefault(code);

    private Task SetLanguagesAsync(IReadOnlyList<string> languages)
    {
        // The list is changed in place: the page that hosts the editor holds it.
        var picked = languages.ToList();
        Preferences.Languages.Clear();
        Preferences.Languages.AddRange(picked);
        return OnChanged.InvokeAsync();
    }

    private Task SetRegionAsync(string? region)
    {
        Preferences.Region = string.IsNullOrEmpty(region) ? null : region;
        return OnChanged.InvokeAsync();
    }

    private Task SetHideAvailableAsync(bool value)
    {
        Preferences.HideAvailable = value;
        return OnChanged.InvokeAsync();
    }

    private Task SetHideRequestedAsync(bool value)
    {
        Preferences.HideRequested = value;
        return OnChanged.InvokeAsync();
    }
}
