using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Features.Discovery.Services;

/// <summary>Reads the titles a search names by their identifier instead of their name.</summary>
public sealed class ExternalIdentifierLookup(
    ExternalCatalogService catalog,
    ITmdbIdFinder tmdbIdFinder,
    ILogger<ExternalIdentifierLookup> logger)
{
    /// <summary>
    /// The titles <paramref name="reference"/> names among <paramref name="mediaTypes"/>: none when
    /// the provider does not know it, and up to one per kind when the kind is not known (a movie
    /// and a series can have the same number at TMDb).
    /// </summary>
    public async Task<IReadOnlyList<ExternalTitle>> FindAsync(
        ExternalIdentifierReference reference, IReadOnlyCollection<MediaType> mediaTypes, CancellationToken cancellationToken = default)
    {
        var titles = new List<ExternalTitle>();
        foreach (var mediaType in reference.MediaTypes.Where(mediaTypes.Contains))
        {
            if (await ResolveIdAsync(reference, mediaType, cancellationToken) is { } id
                && await catalog.GetDetailsAsync(mediaType, id, cancellationToken) is { } details)
                titles.Add(details.Title);
        }

        return titles;
    }

    // Movies and series are read at TMDb, which knows the identifiers of IMDb and TheTVDB.
    private async Task<string?> ResolveIdAsync(
        ExternalIdentifierReference reference, MediaType mediaType, CancellationToken cancellationToken)
    {
        var providerName = reference.Source switch
        {
            ExternalIdentifierSource.Imdb => "imdb",
            ExternalIdentifierSource.Tvdb => "tvdb",
            _ => null
        };
        if (providerName is null)
            return reference.Id;

        try
        {
            return await tmdbIdFinder.FindAsync(mediaType, providerName, reference.Id, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Identifier {ExternalId} of {Source} could not be looked up", reference.Id, providerName);
            return null;
        }
    }
}
