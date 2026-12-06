using K7.Server.Application.Common.Interfaces;
using K7.Shared.Dtos;

namespace K7.Server.Application.Common.Mappings;

public static class TasteProfileMappings
{
    /// <summary>Most affinities of one kind shown on a user profile.</summary>
    public const int ProfilePageMaxPerKind = 8;

    // Kinds a profile shows for video, in reading order. The merged person affinity is left out:
    // it only feeds recommendations, directors and actors are shown apart.
    private static readonly TasteAffinityKind[] _videoKinds =
    [
        TasteAffinityKind.Genre,
        TasteAffinityKind.Studio,
        TasteAffinityKind.Network,
        TasteAffinityKind.Director,
        TasteAffinityKind.Actor,
        TasteAffinityKind.Decade
    ];

    private static readonly TasteAffinityKind[] _musicKinds =
    [
        TasteAffinityKind.Genre,
        TasteAffinityKind.Artist,
        TasteAffinityKind.Decade
    ];

    /// <summary>
    /// Keeps the strongest affinities of each kind, video then music, scored against the
    /// strongest of that kind in its domain. Only what the user likes is kept: dislikes steer
    /// recommendations but are not a profile.
    /// </summary>
    /// <param name="includeEntityIds">
    /// False for another server: the ids of tags, people and artists mean nothing there.
    /// </param>
    public static TasteProfileDto ToDto(this TasteProfile profile, int maxPerKind, bool includeEntityIds = true)
    {
        var affinities = profile.Affinities
            .Where(a => a.Weight > 0 && DisplayedKinds(a.Domain).Contains(a.Kind))
            .GroupBy(a => (a.Domain, a.Kind))
            .OrderBy(g => g.Key.Domain)
            .ThenBy(g => Array.IndexOf(DisplayedKinds(g.Key.Domain), g.Key.Kind))
            .SelectMany(g =>
            {
                var strongest = g.Max(a => a.Weight);
                return g
                    .OrderByDescending(a => a.Weight)
                    .Take(maxPerKind)
                    .Select(a => new TasteAffinityDto
                    {
                        Kind = a.Kind,
                        Domain = a.Domain,
                        EntityId = includeEntityIds ? a.EntityId : null,
                        DisplayName = a.DisplayName,
                        Score = Math.Round(a.Weight / strongest, 3),
                        ItemCount = a.ItemCount
                    });
            })
            .ToList();

        return new TasteProfileDto
        {
            GeneratedAt = profile.GeneratedAt,
            SampleSize = profile.SampleSize,
            VideoSampleSize = profile.VideoSampleSize,
            MusicSampleSize = profile.MusicSampleSize,
            MusicPlayCount = profile.MusicPlayCount,
            Affinities = affinities
        };
    }

    private static TasteAffinityKind[] DisplayedKinds(TasteDomain domain) =>
        domain == TasteDomain.Music ? _musicKinds : _videoKinds;
}
