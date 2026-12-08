using System.Globalization;
using K7.Server.Application.Common.Interfaces;

namespace K7.Server.Application.Features.Discovery.Services;

/// <summary>
/// The genres the Browse view offers for albums. The music provider has no short list of
/// genres suited to a select (its own list holds about two thousand, from the widest to the
/// most obscure), so this one is fixed: common genres, each identified by the tag the
/// provider files release groups under, and named in the language of the server.
/// </summary>
public static class MusicBrowseGenres
{
    private static readonly IReadOnlyList<(string Tag, string English, string French)> _all =
    [
        ("alternative rock", "Alternative rock", "Rock alternatif"),
        ("ambient", "Ambient", "Ambient"),
        ("blues", "Blues", "Blues"),
        ("chanson", "Chanson", "Chanson"),
        ("classical", "Classical", "Musique classique"),
        ("country", "Country", "Country"),
        ("disco", "Disco", "Disco"),
        ("drum and bass", "Drum and bass", "Drum and bass"),
        ("electronic", "Electronic", "\u00c9lectronique"),
        ("folk", "Folk", "Folk"),
        ("funk", "Funk", "Funk"),
        ("hard rock", "Hard rock", "Hard rock"),
        ("heavy metal", "Heavy metal", "Heavy metal"),
        ("hip hop", "Hip hop", "Hip-hop"),
        ("house", "House", "House"),
        ("indie rock", "Indie rock", "Rock ind\u00e9pendant"),
        ("jazz", "Jazz", "Jazz"),
        ("k-pop", "K-pop", "K-pop"),
        ("latin", "Latin", "Musique latine"),
        ("metal", "Metal", "Metal"),
        ("pop", "Pop", "Pop"),
        ("punk", "Punk", "Punk"),
        ("r&b", "R&B", "R&B"),
        ("reggae", "Reggae", "Reggae"),
        ("rock", "Rock", "Rock"),
        ("soul", "Soul", "Soul"),
        ("soundtrack", "Soundtrack", "Bande originale"),
        ("techno", "Techno", "Techno"),
        ("trip hop", "Trip hop", "Trip-hop")
    ];

    /// <summary>The tags of the list.</summary>
    public static IReadOnlyList<string> Tags { get; } = [.. _all.Select(g => g.Tag)];

    /// <summary>The tag as the list spells it, or null when it is not one of the list.</summary>
    public static string? Find(string? tag)
    {
        var asked = tag?.Trim();
        return string.IsNullOrEmpty(asked)
            ? null
            : Tags.FirstOrDefault(t => string.Equals(t, asked, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The genres named in French when the language of the server is French, in English
    /// otherwise, in the alphabetical order of their names.
    /// </summary>
    public static IReadOnlyList<ExternalGenre> For(string? language)
    {
        var french = language is not null && language.StartsWith("fr", StringComparison.OrdinalIgnoreCase);
        return _all
            .Select(g => new ExternalGenre(g.Tag, french ? g.French : g.English))
            .OrderBy(g => g.Name, StringComparer.Create(CultureInfo.InvariantCulture, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace))
            .ToList();
    }
}
