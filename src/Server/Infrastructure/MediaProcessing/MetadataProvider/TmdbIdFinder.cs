using System.Globalization;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Enums;
using TMDbLib.Client;
using TMDbLib.Objects.Find;

namespace K7.Server.Infrastructure.MediaProcessing.MetadataProvider;

internal sealed class TmdbIdFinder(TMDbClient client) : ITmdbIdFinder
{
    public async Task<string?> FindAsync(
        MediaType mediaType,
        string providerName,
        string externalId,
        CancellationToken cancellationToken = default)
    {
        FindExternalSource? source = providerName.Trim().ToLowerInvariant() switch
        {
            "imdb" => FindExternalSource.Imdb,
            "tvdb" when mediaType == MediaType.Serie => FindExternalSource.TvDb,
            _ => null
        };
        if (source is null || string.IsNullOrWhiteSpace(externalId))
            return null;

        await TmdbClientConfiguration.EnsureConfiguredAsync(client, cancellationToken);
        var found = await client.FindAsync(source.Value, externalId.Trim(), cancellationToken: cancellationToken)
            ?? throw new InvalidOperationException("TMDb gave no answer to a lookup by external id.");

        int? id = mediaType switch
        {
            MediaType.Movie => found.MovieResults?.FirstOrDefault()?.Id,
            MediaType.Serie => found.TvResults?.FirstOrDefault()?.Id,
            _ => null
        };
        return id is > 0 ? id.Value.ToString(CultureInfo.InvariantCulture) : null;
    }
}
