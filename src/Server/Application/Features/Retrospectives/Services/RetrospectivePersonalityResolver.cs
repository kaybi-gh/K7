using K7.Shared.Dtos;
using K7.Shared.Enums;

namespace K7.Server.Application.Features.Retrospectives.Services;

/// <summary>
/// Picks the trait that stands out in a retrospective. The rules are tried in order, the most
/// telling first, and the first that holds wins.
/// </summary>
public static class RetrospectivePersonalityResolver
{
    // Below this, a trait would rest on a handful of plays.
    private const int MinPlays = 20;

    private const double TimeOfDayShare = 0.35;
    private const int NightStartHour = 22;
    private const int NightEndHour = 5;
    private const int MorningEndHour = 9;

    private const int MarathonEpisodes = 6;
    private const int ExplorerMinTracks = 50;
    private const double ExplorerDiscoveryShare = 0.6;
    private const double LoyalistPlaysPerTrack = 8;
    private const double SocialSharedPercent = 50;
    private const int CinephileMovies = 20;
    private const int SeriesFanEpisodes = 100;
    private const double MusicLoverRatio = 3;
    private const int RegularActiveDays = 200;

    public static RetrospectivePersonality? Resolve(RetrospectiveDto dto)
    {
        if (dto.TotalPlays < MinPlays)
            return null;

        var total = (double)dto.PlaysByHour.Sum();
        if (total > 0 && dto.PlaysByHour.Count == 24)
        {
            var night = dto.PlaysByHour.Where((_, hour) => hour >= NightStartHour || hour < NightEndHour).Sum();
            if (night / total >= TimeOfDayShare)
                return RetrospectivePersonality.NightOwl;

            var morning = dto.PlaysByHour.Where((_, hour) => hour >= NightEndHour && hour < MorningEndHour).Sum();
            if (morning / total >= TimeOfDayShare)
                return RetrospectivePersonality.EarlyBird;
        }

        var music = dto.Music;
        var video = dto.Video;

        if (video?.BiggestBinge is { Episodes: >= MarathonEpisodes })
            return RetrospectivePersonality.Marathoner;

        if (music is { UniqueTracks: >= ExplorerMinTracks }
            && music.DiscoveredTracks >= music.UniqueTracks * ExplorerDiscoveryShare)
            return RetrospectivePersonality.Explorer;

        if (music is { UniqueTracks: > 0 } && music.Plays >= music.UniqueTracks * LoyalistPlaysPerTrack)
            return RetrospectivePersonality.Loyalist;

        if (video is { SharedPercent: >= SocialSharedPercent })
            return RetrospectivePersonality.Social;

        if (video is { Movies: >= CinephileMovies } && video.Movies * 4 >= video.Episodes)
            return RetrospectivePersonality.Cinephile;

        if (video is { Episodes: >= SeriesFanEpisodes })
            return RetrospectivePersonality.SeriesFan;

        if (music is { Hours: > 0 } && music.Hours >= (video?.Hours ?? 0) * MusicLoverRatio)
            return RetrospectivePersonality.MusicLover;

        if (dto.ActiveDays >= RegularActiveDays)
            return RetrospectivePersonality.Regular;

        return RetrospectivePersonality.Eclectic;
    }
}
