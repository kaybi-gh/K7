using K7.Server.Application.Common.Extensions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Metadatas.PersonRoles;
using K7.Server.Domain.Entities.Ratings;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.Features.Recommendations.Services;

/// <summary>
/// Builds what a user likes from what they finished, replayed, skipped and rated. Everything is
/// counted on the movie, the serie or the album: an episode counts for its serie, a track for
/// its album. Video and music are two tastes: their genres and decades are kept apart.
/// </summary>
public sealed class TasteProfileService(IApplicationDbContext context, IBoundedMemoryCache cache) : ITasteProfileService
{
    private const int MaxProfileItems = 400;
    private const int QueryChunkSize = 500;
    private const double MaxItemSignal = 3;
    private const double RecencyHalfLifeDays = 365;
    private const double MinRecencyFactor = 0.25;

    // User rating normalized to 0..1.
    private const double DislikedRatingThreshold = 0.4;
    private const double LukewarmRatingThreshold = 0.6;
    private const double LikedRatingThreshold = 0.8;
    private const double DislikedSignal = -1;
    private const double LukewarmFactor = 0.5;
    private const double LikedFactor = 1.5;

    private const double SkippedAlbumSignal = -0.5;
    private const double LeadRoleWeight = 0.6;
    private const double SupportingRoleWeight = 0.3;
    private const int LeadRoleMaxOrder = 2;
    private const int SupportingRoleMaxOrder = 7;
    private const double WriterWeight = 0.5;

    // One watched title is not enough to say a user follows a person. A cast is long and the
    // same faces come back by chance: an actor needs one more title than a director.
    private const int MinPersonItems = 2;
    private const int MinDirectorItems = 2;
    private const int MinActorItems = 3;

    private static readonly TimeSpan _cacheDuration = TimeSpan.FromMinutes(30);

    private static readonly HashSet<string> _leadCrewJobs = new(StringComparer.OrdinalIgnoreCase) { "Director", "Creator" };
    private static readonly HashSet<string> _writerCrewJobs = new(StringComparer.OrdinalIgnoreCase) { "Writer", "Screenplay" };

    public static string CacheKey(Guid userId) => $"taste-profile|u:{userId}";

    public async Task<TasteProfile> GetAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var cacheKey = CacheKey(userId);
        if (cache.TryGetValue(cacheKey, out var cached) && cached is TasteProfile cachedProfile)
            return cachedProfile;

        var profile = await BuildAsync(userId, cancellationToken);
        cache.SetWithSize(cacheKey, profile, _cacheDuration);
        return profile;
    }

    private async Task<TasteProfile> BuildAsync(Guid userId, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var items = await LoadPlayedItemsAsync(userId, cancellationToken);
        var signals = items.ToDictionary(x => x.Key, x => x.Value.BaseSignal() * RecencyFactor(x.Value.LastInteractedAt, now));
        await ApplyRatingsAsync(userId, signals, cancellationToken);

        // A title the user rated is known to them, played here or not.
        var consumedIds = signals.Keys.ToHashSet();

        var retained = signals
            .Where(x => x.Value != 0)
            .OrderByDescending(x => Math.Abs(x.Value))
            .Take(MaxProfileItems)
            .ToDictionary(x => x.Key, x => x.Value);

        if (retained.Count == 0)
            return new TasteProfile([], consumedIds, 0, DateTimeOffset.UtcNow);

        // Albums are told apart from movies and series: music is a taste of its own.
        var albumIds = new HashSet<Guid>();
        var accumulator = new AffinityAccumulator(albumIds);
        foreach (var chunk in retained.Keys.Chunk(QueryChunkSize))
        {
            albumIds.UnionWith(await LoadAlbumIdsAsync(chunk, cancellationToken));
            await AddTagsAsync(chunk, retained, accumulator, cancellationToken);
            await AddPersonsAsync(chunk, retained, accumulator, cancellationToken);
            await AddDecadesAndArtistsAsync(chunk, retained, accumulator, cancellationToken);
        }

        var musicSampleSize = retained.Keys.Count(albumIds.Contains);
        return new TasteProfile(accumulator.Build(), consumedIds, retained.Count, DateTimeOffset.UtcNow)
        {
            VideoSampleSize = retained.Count - musicSampleSize,
            MusicSampleSize = musicSampleSize,
            MusicPlayCount = retained.Keys.Where(albumIds.Contains).Sum(id => items.TryGetValue(id, out var item) ? item.Plays : 0)
        };
    }

    private Task<List<Guid>> LoadAlbumIdsAsync(Guid[] mediaIds, CancellationToken cancellationToken) =>
        context.Medias
            .AsNoTracking()
            .OfType<MusicAlbum>()
            .Where(m => mediaIds.Contains(m.Id))
            .Select(m => m.Id)
            .ToListAsync(cancellationToken);

    private async Task<Dictionary<Guid, PlayedItem>> LoadPlayedItemsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var states = await context.UserMediaStates
            .AsNoTracking()
            .Where(s => s.UserId == userId && (s.IsCompleted || s.PlayCount > 0 || s.SkipCount > 0))
            .Where(s => s.Media is Movie || s.Media is SerieEpisode || s.Media is MusicTrack)
            .Select(s => new
            {
                s.MediaId,
                s.IsCompleted,
                s.PlayCount,
                s.SkipCount,
                s.LastInteractedAt,
                SerieId = (Guid?)((SerieEpisode)s.Media).SerieId,
                AlbumId = (Guid?)((MusicTrack)s.Media).AlbumId
            })
            .ToListAsync(cancellationToken);

        var items = new Dictionary<Guid, PlayedItem>();
        foreach (var state in states)
        {
            var kind = state.SerieId.HasValue
                ? PlayedItemKind.Serie
                : state.AlbumId.HasValue ? PlayedItemKind.Album : PlayedItemKind.Movie;
            var id = state.SerieId ?? state.AlbumId ?? state.MediaId;

            if (!items.TryGetValue(id, out var item))
            {
                item = new PlayedItem(kind);
                items[id] = item;
            }

            var plays = Math.Max(state.PlayCount, state.IsCompleted ? 1 : 0);
            item.Plays += plays;
            item.Skips += state.SkipCount;
            if (plays > 0)
                item.PlayedParts++;
            if (state.LastInteractedAt is { } at && (item.LastInteractedAt is null || at > item.LastInteractedAt))
                item.LastInteractedAt = at;
        }

        return items;
    }

    private async Task ApplyRatingsAsync(Guid userId, Dictionary<Guid, double> signals, CancellationToken cancellationToken)
    {
        var ratings = await context.Ratings
            .AsNoTracking()
            .OfType<UserRating>()
            .Where(r => r.UserId == userId && (r.Media is Movie || r.Media is Serie || r.Media is MusicAlbum))
            .Select(r => new { r.MediaId, r.Value, r.MinimumValue, r.MaximumValue })
            .ToListAsync(cancellationToken);

        foreach (var rating in ratings.Where(r => r.MaximumValue > r.MinimumValue))
        {
            var normalized = (rating.Value - rating.MinimumValue) / (rating.MaximumValue - rating.MinimumValue);

            // A rating alone is a signal: a title rated without a recorded play still counts.
            var signal = signals.GetValueOrDefault(rating.MediaId);
            if (signal <= 0)
                signal = 1;

            signals[rating.MediaId] = normalized switch
            {
                < DislikedRatingThreshold => DislikedSignal,
                < LukewarmRatingThreshold => signal * LukewarmFactor,
                >= LikedRatingThreshold => signal * LikedFactor,
                _ => signal
            };
        }
    }

    private async Task AddTagsAsync(
        Guid[] mediaIds,
        Dictionary<Guid, double> signals,
        AffinityAccumulator accumulator,
        CancellationToken cancellationToken)
    {
        var tags = await context.MediaMetadataTags
            .AsNoTracking()
            .Where(mt => mediaIds.Contains(mt.MediaId) && mt.MetadataTag.Kind != MetadataTagKind.ContentRating)
            .Select(mt => new { mt.MediaId, mt.MetadataTagId, mt.MetadataTag.Kind, mt.MetadataTag.DisplayName })
            .ToListAsync(cancellationToken);

        foreach (var tag in tags)
        {
            var kind = tag.Kind switch
            {
                MetadataTagKind.Genre => TasteAffinityKind.Genre,
                MetadataTagKind.Studio => TasteAffinityKind.Studio,
                _ => TasteAffinityKind.Network
            };
            accumulator.Add(kind, tag.MetadataTagId, tag.MetadataTagId.ToString(), tag.DisplayName, signals[tag.MediaId], tag.MediaId);
        }
    }

    private async Task AddPersonsAsync(
        Guid[] mediaIds,
        Dictionary<Guid, double> signals,
        AffinityAccumulator accumulator,
        CancellationToken cancellationToken)
    {
        var roles = await context.PersonRoles
            .AsNoTracking()
            .Where(r => mediaIds.Contains(r.MediaId))
            .Where(r => r.Type == PersonRoleType.CrewMember
                || (r.Type == PersonRoleType.Actor && r.Order != null && r.Order <= SupportingRoleMaxOrder))
            .Select(r => new
            {
                r.MediaId,
                r.PersonId,
                r.Type,
                r.Order,
                r.Person.Name,
                Job = ((CrewMember)r).Job
            })
            .ToListAsync(cancellationToken);

        var weightedRoles = roles
            .Select(r => new
            {
                r.MediaId,
                r.PersonId,
                r.Name,
                Weight = RoleWeight(r.Type, r.Order, r.Job),
                DisplayKind = DisplayKind(r.Type, r.Job)
            })
            .Where(r => r.Weight > 0)
            .ToList();

        // A person with several roles on one title counts once, for the strongest role.
        var strongestRoles = weightedRoles
            .GroupBy(r => (r.MediaId, r.PersonId))
            .Select(g => g.MaxBy(r => r.Weight)!);

        foreach (var role in strongestRoles)
        {
            accumulator.Add(
                TasteAffinityKind.Person,
                role.PersonId,
                role.PersonId.ToString(),
                role.Name,
                signals[role.MediaId] * role.Weight,
                role.MediaId);
        }

        // The same credits again, split by role for display. Someone who directs and acts is
        // followed as both; writers only count in the merged affinity above.
        var displayRoles = weightedRoles
            .Where(r => r.DisplayKind is not null)
            .GroupBy(r => (r.MediaId, r.PersonId, Kind: r.DisplayKind!.Value))
            .Select(g => g.MaxBy(r => r.Weight)!);

        foreach (var role in displayRoles)
        {
            accumulator.Add(
                role.DisplayKind!.Value,
                role.PersonId,
                role.PersonId.ToString(),
                role.Name,
                signals[role.MediaId] * role.Weight,
                role.MediaId);
        }
    }

    private async Task AddDecadesAndArtistsAsync(
        Guid[] mediaIds,
        Dictionary<Guid, double> signals,
        AffinityAccumulator accumulator,
        CancellationToken cancellationToken)
    {
        var medias = await context.Medias
            .AsNoTracking()
            .Where(m => mediaIds.Contains(m.Id))
            .Select(m => new
            {
                m.Id,
                m.ReleaseDate,
                ArtistId = ((MusicAlbum)m).ArtistId,
                ArtistName = ((MusicAlbum)m).Artist!.Title
            })
            .ToListAsync(cancellationToken);

        foreach (var media in medias)
        {
            var signal = signals[media.Id];
            if (media.ReleaseDate is { } releaseDate)
            {
                var decade = (releaseDate.Year / 10 * 10).ToString(System.Globalization.CultureInfo.InvariantCulture);
                accumulator.Add(TasteAffinityKind.Decade, null, decade, decade, signal, media.Id);
            }

            if (media.ArtistId is { } artistId && !string.IsNullOrWhiteSpace(media.ArtistName))
                accumulator.Add(TasteAffinityKind.Artist, artistId, artistId.ToString(), media.ArtistName, signal, media.Id);
        }
    }

    private static double RoleWeight(PersonRoleType type, int? order, string? job)
    {
        if (type == PersonRoleType.Actor)
        {
            return order switch
            {
                <= LeadRoleMaxOrder => LeadRoleWeight,
                <= SupportingRoleMaxOrder => SupportingRoleWeight,
                _ => 0
            };
        }

        if (job is null)
            return 0;

        if (_leadCrewJobs.Contains(job))
            return 1;

        return _writerCrewJobs.Contains(job) ? WriterWeight : 0;
    }

    private static TasteAffinityKind? DisplayKind(PersonRoleType type, string? job)
    {
        if (type == PersonRoleType.Actor)
            return TasteAffinityKind.Actor;

        return job is not null && _leadCrewJobs.Contains(job) ? TasteAffinityKind.Director : null;
    }

    private static int MinItems(TasteAffinityKind kind) => kind switch
    {
        TasteAffinityKind.Person => MinPersonItems,
        TasteAffinityKind.Director => MinDirectorItems,
        TasteAffinityKind.Actor => MinActorItems,
        _ => 1
    };

    private static double RecencyFactor(DateTime? lastInteractedAt, DateTime now)
    {
        if (lastInteractedAt is null)
            return MinRecencyFactor;

        var ageDays = Math.Max(0, (now - lastInteractedAt.Value).TotalDays);
        return Math.Max(MinRecencyFactor, Math.Pow(0.5, ageDays / RecencyHalfLifeDays));
    }

    private enum PlayedItemKind
    {
        Movie,
        Serie,
        Album
    }

    private sealed class PlayedItem(PlayedItemKind kind)
    {
        public int Plays { get; set; }
        public int Skips { get; set; }

        /// <summary>Episodes or tracks played at least once. 1 for a movie.</summary>
        public int PlayedParts { get; set; }

        public DateTime? LastInteractedAt { get; set; }

        public double BaseSignal()
        {
            switch (kind)
            {
                case PlayedItemKind.Movie:
                    // A replay says more than a single viewing.
                    return Plays == 0 ? 0 : Math.Min(MaxItemSignal, 1 + (0.5 * Math.Log2(Plays)));
                case PlayedItemKind.Serie:
                    // 1 episode -> 1, 3 -> 2, 7 or more -> 3: finishing a season outweighs a pilot.
                    return PlayedParts == 0 ? 0 : Math.Min(MaxItemSignal, Math.Log2(1 + PlayedParts));
                default:
                    var net = Plays - (0.5 * Skips);
                    if (net > 0)
                        return Math.Min(MaxItemSignal, Math.Log2(1 + net));

                    return Skips > 0 ? SkippedAlbumSignal : 0;
            }
        }
    }

    /// <summary>
    /// Sums the signals per affinity. A title supports the affinities of its own domain only:
    /// an album never feeds a video genre, nor a movie a music decade.
    /// </summary>
    private sealed class AffinityAccumulator(IReadOnlySet<Guid> albumIds)
    {
        private readonly Dictionary<(TasteAffinityKind Kind, TasteDomain Domain, string Key), Entry> _entries = [];

        public void Add(TasteAffinityKind kind, Guid? entityId, string key, string displayName, double weight, Guid mediaId)
        {
            var domain = albumIds.Contains(mediaId) ? TasteDomain.Music : TasteDomain.Video;
            if (!_entries.TryGetValue((kind, domain, key), out var entry))
            {
                entry = new Entry(entityId, displayName);
                _entries[(kind, domain, key)] = entry;
            }

            entry.Weight += weight;
            entry.MediaIds.Add(mediaId);
        }

        public List<TasteAffinity> Build() =>
            _entries
                .Where(e => e.Value.MediaIds.Count >= MinItems(e.Key.Kind))
                .Where(e => e.Value.Weight != 0)
                .Select(e => new TasteAffinity(
                    e.Key.Kind,
                    e.Value.EntityId,
                    e.Key.Key,
                    e.Value.DisplayName,
                    e.Value.Weight,
                    e.Value.MediaIds.Count,
                    e.Key.Domain))
                .OrderBy(a => a.Domain)
                .ThenBy(a => a.Kind)
                .ThenByDescending(a => a.Weight)
                .ToList();

        private sealed class Entry(Guid? entityId, string displayName)
        {
            public Guid? EntityId { get; } = entityId;
            public string DisplayName { get; } = displayName;
            public double Weight { get; set; }
            public HashSet<Guid> MediaIds { get; } = [];
        }
    }
}
