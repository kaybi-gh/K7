using System.Globalization;
using System.Web;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>What the address of the Browse view of Discover says to show.</summary>
public sealed record DiscoverBrowseQuery
{
    /// <summary>Movies, series or albums (<see cref="MediaType.MusicAlbum"/>).</summary>
    public MediaType MediaType { get; init; } = MediaType.Movie;

    /// <summary>Identifier of the genre at the provider.</summary>
    public string? GenreId { get; init; }

    /// <summary>Name of the genre, for a link that does not know the identifier.</summary>
    public string? GenreName { get; init; }

    public ExternalBrowsePeriod Period { get; init; }
    public int? Year { get; init; }
    public ExternalBrowseSort Sort { get; init; }
    public bool Descending { get; init; } = true;

    /// <summary>Albums only: one of <see cref="MusicReleaseKinds.Requestable"/>.</summary>
    public string? ReleaseKind { get; init; }

    /// <summary>Albums only: the first year of a decade.</summary>
    public int? Decade { get; init; }
}

/// <summary>An order of the Browse view with its direction: one entry of its sort list.</summary>
public readonly record struct DiscoverBrowseSortChoice(ExternalBrowseSort Sort, bool Descending)
{
    /// <summary>Every entry, in the order the list shows them.</summary>
    public static IReadOnlyList<DiscoverBrowseSortChoice> All { get; } =
    [
        new(ExternalBrowseSort.Popularity, true),
        new(ExternalBrowseSort.Popularity, false),
        new(ExternalBrowseSort.Rating, true),
        new(ExternalBrowseSort.Rating, false),
        new(ExternalBrowseSort.ReleaseDate, true),
        new(ExternalBrowseSort.ReleaseDate, false)
    ];

    /// <summary>The entries offered for albums: the music provider only knows dates.</summary>
    public static IReadOnlyList<DiscoverBrowseSortChoice> Music { get; } =
    [
        new(ExternalBrowseSort.ReleaseDate, true),
        new(ExternalBrowseSort.ReleaseDate, false)
    ];

    /// <summary>The entries offered for one kind of title.</summary>
    public static IReadOnlyList<DiscoverBrowseSortChoice> For(MediaType mediaType) =>
        mediaType == MediaType.MusicAlbum ? Music : All;
}

/// <summary>Address of the Browse view of Discover, with its filters in the query string.</summary>
public static class DiscoverBrowseRoutes
{
    public const string Path = "/discover/browse";

    private const string TypeKey = "type";
    private const string GenreKey = "genre";
    private const string GenreNameKey = "genreName";
    private const string PeriodKey = "period";
    private const string YearKey = "year";
    private const string KindKey = "kind";
    private const string DecadeKey = "decade";
    private const string SortKey = "sort";
    private const string DirectionKey = "dir";
    private const string Ascending = "asc";

    /// <summary>Only what differs from the view opened bare is written, so the plain address stays plain.</summary>
    public static string Href(DiscoverBrowseQuery query)
    {
        var parameters = new Dictionary<string, string>();
        if (query.MediaType is MediaType.Serie or MediaType.MusicAlbum)
            parameters[TypeKey] = ExternalTitleRoutes.ToKind(query.MediaType);
        if (!string.IsNullOrWhiteSpace(query.GenreId))
            parameters[GenreKey] = query.GenreId;
        else if (!string.IsNullOrWhiteSpace(query.GenreName))
            parameters[GenreNameKey] = query.GenreName;
        if (query.Period != ExternalBrowsePeriod.Any)
            parameters[PeriodKey] = query.Period.ToString().ToLowerInvariant();
        if (query.Year is { } year)
            parameters[YearKey] = year.ToString(CultureInfo.InvariantCulture);
        if (!string.IsNullOrWhiteSpace(query.ReleaseKind))
            parameters[KindKey] = query.ReleaseKind.ToLowerInvariant();
        if (query.Decade is { } decade)
            parameters[DecadeKey] = decade.ToString(CultureInfo.InvariantCulture);
        if (query.Sort != DefaultSort(query.MediaType))
            parameters[SortKey] = query.Sort.ToString().ToLowerInvariant();
        if (!query.Descending)
            parameters[DirectionKey] = Ascending;

        return parameters.Count == 0
            ? Path
            : $"{Path}?{string.Join('&', parameters.Select(p => $"{p.Key}={Uri.EscapeDataString(p.Value)}"))}";
    }

    /// <summary>The order of a kind of title opened bare: by popularity, albums by date since the music provider knows no popularity.</summary>
    public static ExternalBrowseSort DefaultSort(MediaType mediaType) =>
        mediaType == MediaType.MusicAlbum ? ExternalBrowseSort.ReleaseDate : ExternalBrowseSort.Popularity;

    /// <summary>Reads the filters of an address. A value it does not know counts as not given.</summary>
    public static DiscoverBrowseQuery Parse(string uri)
    {
        var start = uri.IndexOf('?');
        var values = HttpUtility.ParseQueryString(start < 0 ? string.Empty : uri[start..]);

        string? Read(string key) => string.IsNullOrWhiteSpace(values[key]) ? null : values[key];

        var mediaType = ExternalTitleRoutes.ParseKind(Read(TypeKey)) is { } kind && ExternalBrowseRules.IsBrowsable(kind)
            ? kind
            : MediaType.Movie;

        return new DiscoverBrowseQuery
        {
            MediaType = mediaType,
            GenreId = Read(GenreKey),
            GenreName = Read(GenreNameKey),
            Period = Enum.TryParse<ExternalBrowsePeriod>(Read(PeriodKey), ignoreCase: true, out var period) && Enum.IsDefined(period)
                ? period
                : ExternalBrowsePeriod.Any,
            Year = int.TryParse(Read(YearKey), NumberStyles.None, CultureInfo.InvariantCulture, out var year) ? year : null,
            Sort = Enum.TryParse<ExternalBrowseSort>(Read(SortKey), ignoreCase: true, out var sort) && Enum.IsDefined(sort)
                ? sort
                : DefaultSort(mediaType),
            Descending = !string.Equals(Read(DirectionKey), Ascending, StringComparison.OrdinalIgnoreCase),
            ReleaseKind = MusicReleaseKinds.Requestable.FirstOrDefault(
                k => string.Equals(k, Read(KindKey), StringComparison.OrdinalIgnoreCase)),
            Decade = int.TryParse(Read(DecadeKey), NumberStyles.None, CultureInfo.InvariantCulture, out var decade) ? decade : null
        };
    }
}
