using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Models;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Dtos.Entities.Metadatas.Files;
using K7.Shared.Dtos.Home;
using K7.Shared.Interfaces;

namespace K7.Clients.Shared.Mappings;

public static class LiteMediaMappings
{
    public static MediaCardViewModel? ToCardViewModel(
        this LiteMediaDto item,
        IK7ServerService apiClient,
        Func<int, string> seasonFormatter,
        bool useParentTitle = false,
        bool preferEpisodeStill = false,
        bool episodeStillOnly = false,
        MetadataPictureSize pictureSize = MetadataPictureSize.Medium)
    {
        var kind = item switch
        {
            LiteMusicArtistDto => MediaCardKind.Cover,
            LiteMusicAlbumDto => MediaCardKind.Cover,
            LiteMusicTrackDto => MediaCardKind.Cover,
            LiteMovieDto => MediaCardKind.Poster,
            LiteSerieDto => MediaCardKind.Serie,
            LiteSerieSeasonDto => MediaCardKind.Season,
            LiteSerieEpisodeDto => MediaCardKind.Episode,
            _ => (MediaCardKind?)null
        };

        if (kind is null) return null;

        var userState = item.UserState;

        var episodeDto = item as LiteSerieEpisodeDto;
        var trackDto = item as LiteMusicTrackDto;
        var seasonDto = item as LiteSerieSeasonDto;

        var bestPicture = episodeDto is not null && episodeStillOnly
            ? LiteMediaPictureResolver.ResolveEpisodeStill(episodeDto)
            : LiteMediaPictureResolver.ResolvePicture(item);

        var backdropPicture = ResolveHeroBackdropPicture(GetMediaType(item), item.Pictures);

        string? cardTitle;
        if (useParentTitle)
        {
            if (episodeDto is not null)
            {
                cardTitle = episodeDto.SerieTitle ?? item.Title;
            }
            else
            {
                cardTitle = trackDto?.AlbumTitle ?? item.Title;
            }
        }
        else
        {
            cardTitle = episodeDto is not null
                ? $"S{episodeDto.SeasonNumber:D2}E{episodeDto.EpisodeNumber:D2} \u2014 {item.Title}"
                : item.Title;
        }

        var relatedLinks = MediaCardRelatedLinks.FromLite(item);
        var additionalInformations = GetAdditionalInfo(item, seasonDto, episodeDto, seasonFormatter, preferEpisodeStill);

        return new MediaCardViewModel
        {
            Id = item.Id.ToString(),
            ParentId = episodeDto?.SerieId.ToString() ?? seasonDto?.SerieId.ToString() ?? trackDto?.AlbumId.ToString(),
            SeasonNumber = seasonDto?.SeasonNumber ?? episodeDto?.SeasonNumber,
            EpisodeNumber = episodeDto?.EpisodeNumber,
            Kind = kind.Value,
            MediaType = GetMediaType(item),
            UserRating = item.UserRating,
            Title = cardTitle,
            AdditionalInformations = additionalInformations,
            SubtitleHref = ResolveLiteSubtitleHref(item, episodeDto, preferEpisodeStill, relatedLinks),
            TitleHref = ResolveLiteTitleHref(episodeDto, seasonDto, cardTitle, useParentTitle, relatedLinks),
            RelatedLinks = relatedLinks,
            PictureUrl = apiClient.GetAbsoluteUri(bestPicture?.GetUri(pictureSize)?.OriginalString)?.AbsoluteUri,
            BackdropUrl = apiClient.GetAbsoluteUri(
                backdropPicture?.GetUri(MetadataPictureDisplayHelper.SizeFor(ImageDisplayRole.Hero))?.OriginalString)?.AbsoluteUri,
            BackdropColor = backdropPicture?.DominantColor,
            LandscapeUrl = item is LiteMovieDto or LiteSerieDto
                ? ResolveLandscapeCardUrl(backdropPicture, apiClient)
                : null,
            SoftHeroBackdrop = MetadataPictureDisplayHelper.ShouldSoftenTvHeroBackdrop(
                GetMediaType(item),
                backdropPicture),
            Watched = userState?.IsCompleted ?? false,
            Progress = userState?.ProgressPercentage ?? 0,
            SerieSeasonCount = episodeDto?.SerieSeasonCount ?? 1,
            SerieReleaseYear = episodeDto?.SerieReleaseDate?.Year,
            ReleaseYear = item.ReleaseDate?.Year,
            Genres = item.Details?.Genre is { } genre ? [genre] : null,
            ContentRating = item.Details?.ContentRating,
            RuntimeMinutes = item.Details?.RuntimeMinutes,
            Rating = item.Details?.Rating
        };
    }

    private static string? GetAdditionalInfo(
        LiteMediaDto item,
        LiteSerieSeasonDto? season,
        LiteSerieEpisodeDto? episode,
        Func<int, string> seasonFormatter,
        bool preferEpisodeStill = false)
    {
        if (episode is not null && preferEpisodeStill && !string.IsNullOrEmpty(episode.SerieTitle))
            return episode.SerieTitle;

        if (episode is not null)
            return $"S{episode.SeasonNumber:D2}E{episode.EpisodeNumber:D2}";

        if (season is not null)
            return seasonFormatter(season.SeasonNumber);

        if (item is LiteMusicAlbumDto { ArtistName: { Length: > 0 } artistName })
            return artistName;

        if (item is LiteMusicTrackDto { ArtistName: { Length: > 0 } trackArtistName })
            return trackArtistName;

        if (item is LiteMusicArtistDto artist
            && MusicIntelligenceScoreFormatter.Format(artist.IntelligenceScore, artist.IntelligenceScoreMetric) is { } scoreLabel)
            return scoreLabel;

        return item.ReleaseDate?.Year.ToString();
    }

    private static string? ResolveLiteSubtitleHref(
        LiteMediaDto item,
        LiteSerieEpisodeDto? episode,
        bool preferEpisodeStill,
        IReadOnlyList<MediaCardRelatedLink> relatedLinks)
    {
        if (episode is not null && preferEpisodeStill && !string.IsNullOrEmpty(episode.SerieTitle))
            return MediaCardRelatedLinks.SeriesHref(relatedLinks);

        if (item is LiteMusicAlbumDto { ArtistName.Length: > 0 } or LiteMusicTrackDto { ArtistName.Length: > 0 })
            return MediaCardRelatedLinks.ArtistHref(relatedLinks);

        return null;
    }

    private static string? ResolveLiteTitleHref(
        LiteSerieEpisodeDto? episode,
        LiteSerieSeasonDto? season,
        string? cardTitle,
        bool useParentTitle,
        IReadOnlyList<MediaCardRelatedLink> relatedLinks)
    {
        if (useParentTitle && !string.IsNullOrEmpty(episode?.SerieTitle))
            return MediaCardRelatedLinks.SeriesHref(relatedLinks);

        if (season is not null
            && !string.IsNullOrEmpty(season.SerieTitle)
            && string.Equals(cardTitle, season.SerieTitle, StringComparison.Ordinal))
            return MediaCardRelatedLinks.SeriesHref(relatedLinks);

        return null;
    }

    public static MediaCardViewModel ToCardViewModel(
        this HomeFeedItemDto item,
        IK7ServerService apiClient,
        MetadataPictureSize pictureSize = MetadataPictureSize.Medium)
    {
        var kind = item.MediaType switch
        {
            MediaType.MusicAlbum or MediaType.MusicTrack => MediaCardKind.Cover,
            MediaType.Serie => MediaCardKind.Serie,
            MediaType.SerieSeason => MediaCardKind.Season,
            MediaType.SerieEpisode => MediaCardKind.Episode,
            _ => MediaCardKind.Poster
        };

        // Card tile must stay poster-shaped. Stills are landscape and are only for TV hero backdrop.
        var bestPicture = item.MediaType == MediaType.SerieEpisode
            ? item.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Poster)
                ?? item.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Cover)
                ?? item.Pictures?.FirstOrDefault(p =>
                    p.Type is not MetadataPictureType.Still and not MetadataPictureType.Backdrop)
            : item.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Cover)
                ?? item.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Poster)
                ?? item.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Still)
                ?? item.Pictures?.FirstOrDefault();

        var backdropPicture = ResolveHeroBackdropPicture(item.MediaType, item.Pictures);
        var relatedLinks = MediaCardRelatedLinks.FromHome(item);
        var subtitle = ResolveHomeSubtitle(item);

        return new MediaCardViewModel
        {
            Id = item.Id.ToString(),
            ParentId = item.RelatedSerieId?.ToString() ?? item.RelatedAlbumId?.ToString(),
            SeasonNumber = item.RelatedSeasonNumber,
            Kind = kind,
            MediaType = item.MediaType,
            Title = item.Title,
            AdditionalInformations = subtitle,
            SubtitleHref = string.IsNullOrEmpty(item.AdditionalInfo)
                ? null
                : MediaCardRelatedLinks.ArtistHref(relatedLinks),
            TitleHref = ResolveHomeTitleHref(item, relatedLinks),
            RelatedLinks = relatedLinks,
            PictureUrl = ResolveCardPictureUrl(bestPicture, apiClient, pictureSize),
            BackdropUrl = ResolveHeroPictureUrl(backdropPicture, apiClient),
            BackdropColor = backdropPicture?.DominantColor,
            LandscapeUrl = ResolveLandscapeCardUrl(backdropPicture, apiClient),
            LogoUrl = ResolveCardPictureUrl(
                item.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Logo),
                apiClient),
            SoftHeroBackdrop = MetadataPictureDisplayHelper.ShouldSoftenTvHeroBackdrop(
                item.MediaType,
                backdropPicture),
            Watched = item.Watched,
            Progress = item.Progress,
            GroupCount = item.GroupCount,
            NavigationTarget = item.NavigationTarget,
            Overview = item.Overview,
            Genres = item.Genres,
            ContentRating = item.ContentRating,
            RuntimeMinutes = item.RuntimeMinutes,
            Rating = item.Rating,
            ReleaseYear = item.ReleaseDate?.Year
        };
    }

    private static string? ResolveHomeSubtitle(HomeFeedItemDto item)
    {
        if (!string.IsNullOrEmpty(item.AdditionalInfo))
            return item.AdditionalInfo;

        if (item.MediaType == MediaType.SerieSeason && item.RelatedSeasonNumber is not null)
            return null;

        return item.ReleaseDate?.Year.ToString();
    }

    private static string? ResolveHomeTitleHref(
        HomeFeedItemDto item,
        IReadOnlyList<MediaCardRelatedLink> relatedLinks)
    {
        if (item.MediaType is not (MediaType.SerieEpisode or MediaType.SerieSeason))
            return null;

        var href = MediaCardRelatedLinks.SeriesHref(relatedLinks);
        if (string.IsNullOrEmpty(href) || MediaCardRelatedLinks.MatchesCard(href, item.NavigationTarget))
            return null;

        return href;
    }

    public static bool HasHeroDetails(this MediaCardViewModel item) =>
        item.Overview is not null
        || item.Genres is not null
        || item.Rating is not null
        || item.ContentRating is not null
        || item.RuntimeMinutes is not null;

    public static MediaCardViewModel WithHeroDetailsFromMedia(
        this MediaCardViewModel source,
        MediaDto media,
        IK7ServerService apiClient)
    {
        var backdropPicture = ResolveHeroBackdropPictureFromMedia(media);
        var backdropUrl = backdropPicture is not null
            ? ResolveHeroPictureUrl(backdropPicture, apiClient)
            : source.BackdropUrl;

        var softHeroBackdrop = MetadataPictureDisplayHelper.ShouldSoftenTvHeroBackdrop(
            source.MediaType,
            backdropPicture);
        if (backdropPicture is null && !softHeroBackdrop)
            softHeroBackdrop = source.SoftHeroBackdrop;

        var heroSubtitle = GetHeroAdditionalInformations(media);
        var heroLinks = MediaCardRelatedLinks.FromMedia(media);

        return source with
        {
            Overview = GetOverview(media),
            Genres = media.Genres,
            ContentRating = GetContentRating(media),
            RuntimeMinutes = GetRuntimeMinutes(media),
            Rating = GetBestRating(media.Ratings),
            ReleaseYear = source.ReleaseYear ?? media.ReleaseDate?.Year,
            BackdropUrl = backdropUrl ?? source.BackdropUrl,
            BackdropColor = backdropUrl is not null && backdropPicture is not null ? backdropPicture.DominantColor : source.BackdropColor,
            SoftHeroBackdrop = softHeroBackdrop,
            AdditionalInformations = heroSubtitle ?? source.AdditionalInformations,
            SubtitleHref = heroSubtitle is not null
                ? MediaCardRelatedLinks.ArtistHref(heroLinks) ?? source.SubtitleHref
                : source.SubtitleHref,
            RelatedLinks = heroLinks.Count > 0 ? heroLinks : source.RelatedLinks
        };
    }

    private static string? GetHeroAdditionalInformations(MediaDto media) => media switch
    {
        MusicAlbumDto album => album.ArtistName,
        MusicTrackDto track => track.ArtistName,
        _ => null
    };

    private static string? GetOverview(MediaDto media) => media switch
    {
        MovieDto movie => movie.TagLine ?? movie.Overview,
        SerieDto serie => serie.Overview,
        SerieEpisodeDto episode => episode.Overview,
        MusicAlbumDto album => album.Overview,
        _ => null
    };

    private static string? GetContentRating(MediaDto media) => media switch
    {
        MovieDto movie => movie.ContentRating,
        SerieDto serie => serie.ContentRating,
        _ => null
    };

    private static int? GetRuntimeMinutes(MediaDto media) => media switch
    {
        SerieEpisodeDto episode => PositiveMinutes(episode.Runtime) ?? GetVideoDurationMinutes(media),
        SerieDto serie => PositiveMinutes(serie.Runtime),
        MovieDto => GetVideoDurationMinutes(media),
        _ => null
    };

    private static int? PositiveMinutes(int? minutes) => minutes is > 0 ? minutes : null;

    private static int? GetVideoDurationMinutes(MediaDto media)
    {
        foreach (var file in media.IndexedFiles ?? [])
        {
            if (file.FileMetadata is VideoFileMetadataDto video && video.Duration.TotalMinutes >= 1)
                return (int)video.Duration.TotalMinutes;
        }

        foreach (var file in media.RemoteIndexedFiles ?? [])
        {
            if (file.Duration is { } duration && duration.TotalMinutes >= 1)
                return (int)duration.TotalMinutes;
        }

        return null;
    }

    private static double? GetBestRating(IReadOnlyList<RatingDto>? ratings)
    {
        var rating = ratings?.FirstOrDefault(r => r.MaximumValue is > 0);
        if (rating?.Value is null || rating.MaximumValue is null or 0)
            return null;

        return Math.Round(rating.Value.Value / rating.MaximumValue.Value * 10, 1);
    }

    public static string? ResolveHeroBackdropUrl(this MediaCardViewModel item) =>
        item.BackdropUrl ?? item.PictureUrl;

    private static MetadataPictureDto? ResolveHeroBackdropPicture(
        MediaType mediaType,
        IReadOnlyList<MetadataPictureDto>? pictures) =>
        mediaType switch
        {
            MediaType.SerieEpisode =>
                pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Still)
                ?? pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Backdrop),
            MediaType.MusicAlbum or MediaType.MusicTrack or MediaType.MusicArtist =>
                pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Cover)
                ?? pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Poster)
                ?? pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Backdrop),
            _ => pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Backdrop)
        };

    private static MetadataPictureDto? ResolveHeroBackdropPictureFromMedia(MediaDto media)
    {
        var pictures = media.Pictures;
        return media switch
        {
            MusicAlbumDto or MusicTrackDto or MusicArtistDto =>
                pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Cover)
                ?? pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Poster)
                ?? pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Backdrop),
            SerieEpisodeDto =>
                pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Still)
                ?? pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Backdrop),
            _ => pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Backdrop)
        };
    }

    private static string? ResolveCardPictureUrl(
        MetadataPictureDto? picture,
        IK7ServerService apiClient,
        MetadataPictureSize preferredSize = MetadataPictureSize.Medium)
    {
        if (picture?.Uri is null)
            return null;

        var size = MetadataPictureDisplayHelper.GetBestDisplaySize(
            picture,
            preferredSize,
            MetadataPictureSize.Medium);
        var uri = apiClient.GetAbsoluteUri(picture.GetUri(size)?.OriginalString)?.AbsoluteUri;
        return uri;
    }

    // Wide card picture: only real landscape art. Covers and posters keep their own shape.
    private static string? ResolveLandscapeCardUrl(MetadataPictureDto? picture, IK7ServerService apiClient) =>
        picture?.Type is MetadataPictureType.Backdrop or MetadataPictureType.Still
            ? ResolveCardPictureUrl(picture, apiClient)
            : null;

    private static string? ResolveHeroPictureUrl(
        MetadataPictureDto? picture,
        IK7ServerService apiClient)
    {
        if (picture?.Uri is null)
            return null;

        // TV / card heroes: cap backdrops at Medium. Stills and covers stay original.
        // No cache-buster: Home / Movie / Serie must share the same URL so the
        // browser can reuse the already-decoded Medium backdrop.
        var size = picture.Type == MetadataPictureType.Backdrop
            ? MetadataPictureDisplayHelper.SizeForHeroBackdrop()
            : MetadataPictureDisplayHelper.SizeFor(ImageDisplayRole.Hero);
        var uri = apiClient.GetAbsoluteUri(picture.GetUri(size)?.OriginalString)?.AbsoluteUri;
        return uri;
    }

    private static MediaType GetMediaType(LiteMediaDto item) => item switch
    {
        LiteMovieDto => MediaType.Movie,
        LiteMusicAlbumDto => MediaType.MusicAlbum,
        LiteMusicTrackDto => MediaType.MusicTrack,
        LiteMusicArtistDto => MediaType.MusicArtist,
        LiteSerieDto => MediaType.Serie,
        LiteSerieSeasonDto => MediaType.SerieSeason,
        LiteSerieEpisodeDto => MediaType.SerieEpisode,
        _ => throw new InvalidOperationException($"Unsupported media type: {item.GetType().Name}")
    };
}
