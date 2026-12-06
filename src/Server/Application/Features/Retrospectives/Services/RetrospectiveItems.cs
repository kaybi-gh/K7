using K7.Shared.Dtos;
using K7.Shared.Enums;

namespace K7.Server.Application.Features.Retrospectives.Services;

/// <summary>
/// Walks every ranked item of a retrospective, wherever it sits, so that images are attached
/// and ids removed in one place.
/// </summary>
public static class RetrospectiveItems
{
    public static IEnumerable<RetrospectiveItemDto> Enumerate(RetrospectiveDto dto)
    {
        foreach (var month in dto.Months)
        {
            if (month.TopTrack is { } track)
                yield return track;
        }

        if (dto.Music is { } music)
        {
            foreach (var item in music.TopTracks.Concat(music.TopArtists).Concat(music.TopAlbums))
                yield return item;

            if (music.MostRepeated is { } repeat)
                yield return repeat.Track;

            if (music.LateNightTrack is { } lateNight)
                yield return lateNight;
        }

        if (dto.Video is { } video)
        {
            foreach (var item in video.TopMovies.Concat(video.TopSeries))
                yield return item;

            if (video.BiggestBinge is { } binge)
                yield return binge.Serie;
        }

        if (dto.Reviews is { } reviews)
        {
            foreach (var item in (reviews.Highest?.Items ?? []).Concat(reviews.Lowest?.Items ?? []))
                yield return item;
        }

        foreach (var fact in dto.Facts)
        {
            if (fact.Item is { } item)
                yield return item;

            if (fact.OtherItem is { } other)
                yield return other;
        }
    }

    public static RetrospectiveDto Map(RetrospectiveDto dto, Func<RetrospectiveItemDto, RetrospectiveItemDto> map) =>
        dto with
        {
            Months = dto.Months
                .Select(m => m.TopTrack is null ? m : m with { TopTrack = map(m.TopTrack) })
                .ToList(),
            Music = dto.Music is not { } music
                ? null
                : music with
                {
                    TopTracks = music.TopTracks.Select(map).ToList(),
                    TopArtists = music.TopArtists.Select(map).ToList(),
                    TopAlbums = music.TopAlbums.Select(map).ToList(),
                    MostRepeated = music.MostRepeated is null
                        ? null
                        : music.MostRepeated with { Track = map(music.MostRepeated.Track) },
                    LateNightTrack = music.LateNightTrack is null ? null : map(music.LateNightTrack)
                },
            Video = dto.Video is not { } video
                ? null
                : video with
                {
                    TopMovies = video.TopMovies.Select(map).ToList(),
                    TopSeries = video.TopSeries.Select(map).ToList(),
                    BiggestBinge = video.BiggestBinge is null
                        ? null
                        : video.BiggestBinge with { Serie = map(video.BiggestBinge.Serie) }
                },
            Reviews = dto.Reviews is not { } reviews
                ? null
                : reviews with
                {
                    Highest = reviews.Highest is null
                        ? null
                        : reviews.Highest with { Items = reviews.Highest.Items.Select(map).ToList() },
                    Lowest = reviews.Lowest is null
                        ? null
                        : reviews.Lowest with { Items = reviews.Lowest.Items.Select(map).ToList() }
                },
            Facts = dto.Facts
                .Select(f => f with
                {
                    Item = f.Item is null ? null : map(f.Item),
                    OtherItem = f.OtherItem is null ? null : map(f.OtherItem)
                })
                .ToList()
        };

    /// <summary>
    /// The retrospective as someone else reads it: named after its owner, without the ids of
    /// the library (a visitor cannot open them) nor the rank among the users of the server.
    /// Ratings and reviews have a sharing scope of their own, which sharing a retrospective
    /// does not widen: they stay with the owner, and so does what compares them to the others.
    /// </summary>
    /// <param name="keepImages">
    /// False for another server: picture addresses only resolve on the server that holds them.
    /// </param>
    public static RetrospectiveDto ForViewer(this RetrospectiveDto dto, string? ownerDisplayName, bool keepImages)
    {
        var shared = Map(dto, item => item with { Id = null, ImageUrl = keepImages ? item.ImageUrl : null });

        return shared with
        {
            OwnerDisplayName = ownerDisplayName,
            ServerRank = null,
            Reviews = null,
            Distinctions = [],
            Facts = shared.Facts
                .Where(f => f.Kind is not (RetrospectiveFactKind.OnlyOne or RetrospectiveFactKind.AgainstTheGrain))
                .ToList(),
            Video = shared.Video is not { } video
                ? null
                : video with
                {
                    TopDirectors = video.TopDirectors.Select(d => d with { Id = null }).ToList(),
                    TopActors = video.TopActors.Select(a => a with { Id = null }).ToList(),
                    TopDecades = video.TopDecades.Select(d => d with { Id = null }).ToList()
                }
        };
    }
}
