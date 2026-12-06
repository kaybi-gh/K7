using K7.Server.Application.Common.Extensions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.Scrobbling.Services;
using K7.Server.Application.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Medias;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Entities.Medias;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Features.Medias.Queries.GetSimilarMusicArtists;

[Authorize(Roles = $"{Roles.Guest},{Roles.User},{Roles.Administrator}")]
public record GetSimilarMusicArtistsQuery : IRequest<IReadOnlyList<LiteMusicArtistDto>>
{
    public required Guid ArtistId { get; init; }
    public int Count { get; init; } = 12;
}

public class GetSimilarMusicArtistsQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IMediaAccessGuard accessGuard,
    IMusicIntelligenceService musicIntelligenceService,
    LastFmClient lastFmClient,
    IBoundedMemoryCache cache,
    ILogger<GetSimilarMusicArtistsQueryHandler> logger)
    : IRequestHandler<GetSimilarMusicArtistsQuery, IReadOnlyList<LiteMusicArtistDto>>
{
    private const int LastFmCandidateCount = 100;

    private static readonly TimeSpan _lastFmCacheDuration = TimeSpan.FromHours(24);

    public async Task<IReadOnlyList<LiteMusicArtistDto>> Handle(
        GetSimilarMusicArtistsQuery request,
        CancellationToken cancellationToken)
    {
        await accessGuard.EnsureAccessAsync(request.ArtistId, cancellationToken);

        if (!await musicIntelligenceService.IsAvailableAsync(cancellationToken))
            return await GetLastFmSimilarArtistsAsync(request, cancellationToken);

        var artist = await context.Medias
            .AsNoTracking()
            .OfType<MusicArtist>()
            .FirstOrDefaultAsync(a => a.Id == request.ArtistId, cancellationToken);

        if (artist is null)
            return [];

        // Over-fetch a bit so name/id resolution can drop unmatched rows.
        // Clamp min must stay <= max (Count can be > 36 from browse filters).
        var candidateCount = Math.Clamp(request.Count * 3, request.Count, Math.Max(request.Count, 72));
        var matches = await musicIntelligenceService.GetSimilarArtistsAsync(
            request.ArtistId,
            artist.Title,
            candidateCount,
            cancellationToken);

        if (matches.Count == 0)
            return [];

        var parsedIds = matches
            .Select(m => Guid.TryParse(m.ArtistId, out var id) ? id : (Guid?)null)
            .Where(id => id.HasValue && id != request.ArtistId)
            .Select(id => id!.Value)
            .Distinct()
            .ToList();

        var artistsById = await LoadArtistsByIdsAsync(parsedIds, currentUser.Id, cancellationToken);

        var unresolvedNames = matches
            .Where(m => !Guid.TryParse(m.ArtistId, out var id) || !artistsById.ContainsKey(id))
            .Select(m => m.Artist)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var artistsByName = unresolvedNames.Count == 0
            ? new Dictionary<string, MusicArtist>(StringComparer.OrdinalIgnoreCase)
            : await LoadArtistsByNamesAsync(unresolvedNames, request.ArtistId, currentUser.Id, cancellationToken);

        var result = new List<LiteMusicArtistDto>();
        var seen = new HashSet<Guid>();

        foreach (var match in matches)
        {
            MusicArtist? resolved = null;

            if (Guid.TryParse(match.ArtistId, out var id) && artistsById.TryGetValue(id, out var byId))
                resolved = byId;
            else if (!string.IsNullOrWhiteSpace(match.Artist) && artistsByName.TryGetValue(match.Artist, out var byName))
                resolved = byName;

            if (resolved is null || !seen.Add(resolved.Id))
                continue;

            var lite = (LiteMusicArtistDto)resolved.ToLiteMediaDto();
            result.Add(lite with
            {
                IntelligenceScore = match.Divergence,
                IntelligenceScoreMetric = match.Divergence is null ? null : "divergence"
            });
            if (result.Count >= request.Count)
                break;
        }

        return result;
    }

    /// <summary>
    /// Fallback when music intelligence is off or unreachable: the artists Last.fm lists as
    /// similar, kept when they are in the catalog. Nothing when Last.fm is not configured.
    /// </summary>
    private async Task<IReadOnlyList<LiteMusicArtistDto>> GetLastFmSimilarArtistsAsync(
        GetSimilarMusicArtistsQuery request,
        CancellationToken cancellationToken)
    {
        if (!await lastFmClient.IsConfiguredAsync(cancellationToken))
            return [];

        var artistName = await context.Medias
            .AsNoTracking()
            .OfType<MusicArtist>()
            .Where(a => a.Id == request.ArtistId)
            .Select(a => a.Title)
            .FirstOrDefaultAsync(cancellationToken);

        if (string.IsNullOrWhiteSpace(artistName))
            return [];

        var names = await GetLastFmSimilarNamesAsync(request.ArtistId, artistName, cancellationToken);
        if (names.Count == 0)
            return [];

        var artistsByName = await LoadArtistsByNamesAsync(names, request.ArtistId, currentUser.Id, cancellationToken);
        var result = new List<LiteMusicArtistDto>();
        var seen = new HashSet<Guid>();
        foreach (var name in names)
        {
            if (!artistsByName.TryGetValue(name, out var artist) || !seen.Add(artist.Id))
                continue;

            result.Add((LiteMusicArtistDto)artist.ToLiteMediaDto());
            if (result.Count >= request.Count)
                break;
        }

        return result;
    }

    private async Task<IReadOnlyList<string>> GetLastFmSimilarNamesAsync(
        Guid artistId,
        string artistName,
        CancellationToken cancellationToken)
    {
        var cacheKey = $"lastfm-similar-artists|{artistId}";
        if (cache.TryGetValue(cacheKey, out var cached) && cached is IReadOnlyList<string> cachedNames)
            return cachedNames;

        IReadOnlyList<string> names;
        try
        {
            names = await lastFmClient.GetSimilarArtistNamesAsync(artistName, LastFmCandidateCount, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException)
        {
            // Unknown artist or Last.fm unreachable: the page simply shows no similar artists.
            logger.LogWarning(ex, "Last.fm similar artists lookup failed for artist {ArtistId}", artistId);
            return [];
        }

        cache.SetWithSize(cacheKey, names, _lastFmCacheDuration);
        return names;
    }

    private async Task<Dictionary<Guid, MusicArtist>> LoadArtistsByIdsAsync(
        IReadOnlyList<Guid> artistIds,
        Guid? userId,
        CancellationToken cancellationToken)
    {
        if (artistIds.Count == 0)
            return [];

        var query = context.Medias
            .AsNoTracking()
            .OfType<MusicArtist>()
            .Include(a => a.Pictures)
                .ThenInclude(p => p.Variants)
            .Include(a => a.Ratings)
            .Where(a => artistIds.Contains(a.Id))
            .AsSplitQuery();

        if (userId.HasValue)
            query = query.Include(a => a.UserMediaStates.Where(s => s.UserId == userId.Value));

        var artists = await query.ToListAsync(cancellationToken);
        MediaRatingScope.ScopeToUser(artists, userId);
        return artists.ToDictionary(a => a.Id);
    }

    private async Task<Dictionary<string, MusicArtist>> LoadArtistsByNamesAsync(
        IReadOnlyList<string> names,
        Guid excludeArtistId,
        Guid? userId,
        CancellationToken cancellationToken)
    {
        var lowered = names
            .Select(n => n.ToLowerInvariant())
            .ToHashSet();

        var query = context.Medias
            .AsNoTracking()
            .OfType<MusicArtist>()
            .Include(a => a.Pictures)
                .ThenInclude(p => p.Variants)
            .Include(a => a.Ratings)
            .Where(a => a.Id != excludeArtistId && a.Title != null && lowered.Contains(a.Title.ToLower()))
            .AsSplitQuery();

        if (userId.HasValue)
            query = query.Include(a => a.UserMediaStates.Where(s => s.UserId == userId.Value));

        var artists = await query.ToListAsync(cancellationToken);
        MediaRatingScope.ScopeToUser(artists, userId);

        return artists
            .GroupBy(a => a.Title!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
    }
}
