using K7.Server.Domain.Entities;
using K7.Server.Domain.Helpers;

namespace K7.Server.Infrastructure.MediaProcessing.MetadataProvider.Tvdb;

internal static class TvdbExternalIdMapper
{
    /// <summary>
    /// The TheTVDB source of a link to a TMDb movie. A link to a TMDb show has its own source
    /// (12), under the same name: only the type tells a movie number from a show number. A
    /// special that is a movie carries this link, the series and its episodes the other one.
    /// </summary>
    public const int TmdbMovieSourceType = 10;

    public static List<ExternalId> BuildExternalIds(string primaryTvdbId, IReadOnlyList<TvdbRemoteId>? remoteIds)
    {
        var ids = new List<ExternalId>
        {
            new() { ProviderName = "tvdb", Value = primaryTvdbId }
        };

        if (remoteIds is null)
            return ids;

        foreach (var remote in remoteIds)
        {
            if (string.IsNullOrWhiteSpace(remote.Id) || string.IsNullOrWhiteSpace(remote.SourceName))
                continue;

            var providerName = remote.Type == TmdbMovieSourceType
                ? MediaExternalIdRules.TmdbMovieProviderName
                : MapRemoteSourceToProviderName(remote.SourceName);
            if (providerName is null || ids.Any(i => i.ProviderName == providerName))
                continue;

            // TheTVDB links are typed in by its contributors: a TMDb link holding an IMDb id is
            // left out rather than stored as a TMDb id that matches nothing.
            var value = providerName == MediaExternalIdRules.TmdbMovieProviderName
                ? ReadTmdbMovieId(remote.Id)
                : remote.Id.Trim();
            if (!MediaExternalIdRules.IsValid(providerName, value))
                continue;

            ids.Add(new ExternalId { ProviderName = providerName, Value = value });
        }

        return ids;
    }

    // A movie link of TheTVDB sometimes ends with a suffix ("810693-0"): the number is what
    // TMDb gives, the rest is left out. Anything else stays as it is, and is checked as an id.
    private static string ReadTmdbMovieId(string value)
    {
        var trimmed = value.Trim();
        var dash = trimmed.IndexOf('-');
        return dash > 0 && trimmed[..dash].All(char.IsAsciiDigit) ? trimmed[..dash] : trimmed;
    }

    internal static string? MapRemoteSourceToProviderName(string sourceName)
    {
        var normalized = sourceName.Trim().ToLowerInvariant();

        return normalized switch
        {
            "imdb" or "imdb id" or "imdb.com" => "imdb",
            "tmdb" or "themoviedb" or "the movie db" or "themoviedb.com" => "tmdb",
            "tvmaze" or "tv maze" or "tvmaze.com" => "tvmaze",
            "eidr" or "eidr.com" => "eidr",
            "wikidata" or "wikidata.org" => "wikidata",
            "wikipedia" or "wikipedia.org" => "wikipedia",
            _ => null
        };
    }
}
