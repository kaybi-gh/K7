using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// The taste of someone in video or in music, read at a glance: an upright bar with each genre
/// written next to its share, then a few names. No figures besides, the statistics have them.
/// </summary>
public partial class TasteDomainCard
{
    /// <summary>Most genres the bar can hold. The others go in <see cref="OtherGenres"/>.</summary>
    public const int MaxGenres = 5;

    private const int NeutralTone = 5;

    [Parameter, EditorRequired] public string Icon { get; set; } = "";
    [Parameter, EditorRequired] public string Title { get; set; } = "";

    /// <summary>What the profile rests on, under the title.</summary>
    [Parameter] public string Basis { get; set; } = "";

    /// <summary>The strongest genres, strongest first.</summary>
    [Parameter] public IReadOnlyList<TasteGenre> Genres { get; set; } = [];

    /// <summary>A sentence naming the genres left out of the bar.</summary>
    [Parameter] public string? OtherGenres { get; set; }

    [Parameter] public IReadOnlyList<TasteFact> Facts { get; set; } = [];
}

/// <param name="Weight">How strong the taste is: the height of its part of the bar.</param>
/// <param name="CountText">How many titles it rests on, on hover and on focus.</param>
public sealed record TasteGenre(string Label, double Weight, string CountText);

public sealed record TasteFact(string Label, IReadOnlyList<TasteName> Names);

public sealed record TasteName(string Label, string? Href = null);
