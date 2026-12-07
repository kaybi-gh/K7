using System.Globalization;
using System.Web;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>What the address of the Browse view of Discover says to show.</summary>
public sealed record DiscoverBrowseQuery
{
    public MediaType MediaType { get; init; } = MediaType.Movie;

    /// <summary>Identifier of the genre at the provider.</summary>
    public string? GenreId { get; init; }

    /// <summary>Name of the genre, for a link that does not know the identifier.</summary>
    public string? GenreName { get; init; }

    public ExternalBrowsePeriod Period { get; init; }
    public int? Year { get; init; }
    public ExternalBrowseSort Sort { get; init; }
    public bool Descending { get; init; } = true;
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
    private const string SortKey = "sort";
    private const string DirectionKey = "dir";
    private const string Ascending = "asc";

    /// <summary>Only what differs from the view opened bare is written, so the plain address stays plain.</summary>
    public static string Href(DiscoverBrowseQuery query)
    {
        var parameters = new Dictionary<string, string>();
        if (query.MediaType == MediaType.Serie)
            parameters[TypeKey] = ExternalTitleRoutes.SerieKind;
        if (!string.IsNullOrWhiteSpace(query.GenreId))
            parameters[GenreKey] = query.GenreId;
        else if (!string.IsNullOrWhiteSpace(query.GenreName))
            parameters[GenreNameKey] = query.GenreName;
        if (query.Period != ExternalBrowsePeriod.Any)
            parameters[PeriodKey] = query.Period.ToString().ToLowerInvariant();
        if (query.Year is { } year)
            parameters[YearKey] = year.ToString(CultureInfo.InvariantCulture);
        if (query.Sort != ExternalBrowseSort.Popularity)
            parameters[SortKey] = query.Sort.ToString().ToLowerInvariant();
        if (!query.Descending)
            parameters[DirectionKey] = Ascending;

        return parameters.Count == 0
            ? Path
            : $"{Path}?{string.Join('&', parameters.Select(p => $"{p.Key}={Uri.EscapeDataString(p.Value)}"))}";
    }

    /// <summary>Reads the filters of an address. A value it does not know counts as not given.</summary>
    public static DiscoverBrowseQuery Parse(string uri)
    {
        var start = uri.IndexOf('?');
        var values = HttpUtility.ParseQueryString(start < 0 ? string.Empty : uri[start..]);

        string? Read(string key) => string.IsNullOrWhiteSpace(values[key]) ? null : values[key];

        return new DiscoverBrowseQuery
        {
            MediaType = ExternalTitleRoutes.ParseKind(Read(TypeKey)) ?? MediaType.Movie,
            GenreId = Read(GenreKey),
            GenreName = Read(GenreNameKey),
            Period = Enum.TryParse<ExternalBrowsePeriod>(Read(PeriodKey), ignoreCase: true, out var period) && Enum.IsDefined(period)
                ? period
                : ExternalBrowsePeriod.Any,
            Year = int.TryParse(Read(YearKey), NumberStyles.None, CultureInfo.InvariantCulture, out var year) ? year : null,
            Sort = Enum.TryParse<ExternalBrowseSort>(Read(SortKey), ignoreCase: true, out var sort) && Enum.IsDefined(sort)
                ? sort
                : ExternalBrowseSort.Popularity,
            Descending = !string.Equals(Read(DirectionKey), Ascending, StringComparison.OrdinalIgnoreCase)
        };
    }
}
