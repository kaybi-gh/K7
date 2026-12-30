using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Dtos.Entities.PersonRoles;
using K7.Shared.Dtos.Requests;
using K7.Shared.Enums;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Pages.Music;

public partial class MusicArtistDetail : IAsyncDisposable
{
    [Inject] private ThemeService ThemeService { get; set; } = default!;
    [Parameter]
    public required string Id { get; set; }

    [Inject]
    private IAudioPlayerService Audio { get; set; } = default!;

    [Inject]
    private IK7DialogService DialogService { get; set; } = default!;

    [Inject]
    private IK7Snackbar Snackbar { get; set; } = default!;

    [Inject]
    private IServerPreferencesService ServerPreferences { get; set; } = default!;

    [Inject]
    private IFeatureAccessService FeatureAccess { get; set; } = default!;

    [Inject]
    private ILibraryService LibraryService { get; set; } = default!;

    [Inject]
    private NavigationManager NavigationManager { get; set; } = default!;

    [Inject]
    private K7HubClient K7HubClient { get; set; } = default!;

    [Inject]
    private IJSRuntime JSRuntime { get; set; } = default!;

    [Inject]
    private ISpatialNavService SpatialNav { get; set; } = default!;

    private MusicArtistDto? _artist;
    private string? _portraitUrl;
    private string? _backdropUrl;
    private string? _backdropHighResUrl;
    private string? _dominantColor;
    private List<MediaCardViewModel> _albums = [];
    private List<MediaCardViewModel> _similarArtists = [];
    private List<TopTrackViewModel> _topTracks = [];
    private List<TrackViewModel> _tracks = [];
    private List<LitePersonRoleDto> _members = [];
    private bool _loading = true;
    private bool _loadFailed;
    private int _loadVersion;
    private bool _canRate;
    private bool _isAdmin;
    private bool _canReportIssues;
    private bool _musicIntelligenceAvailable;
    private int? _artistUserRating;
    private MediaMetadataRefreshWatcher? _metadataRefreshWatcher;

    // The rows picked in the settings of this kind of page.
    private bool Shows(MediaPageRows row) => SkinClasses.ShowsRow(ThemeService.Settings, MediaPageKind.Artist, row);

    private bool HasTopTracksRow => _topTracks.Count > 0 && Shows(MediaPageRows.TopTracks);

    private bool HasSimilarArtistsRow => _similarArtists.Count > 0 && Shows(MediaPageRows.SimilarArtists);

    private bool HasMembersRow => _members.Count > 0 && Shows(MediaPageRows.Members);

    private bool HasBelowContent => _albums.Count > 0 || HasSimilarArtistsRow || HasMembersRow || HasTopTracksRow;

    protected override void OnInitialized()
    {
        _metadataRefreshWatcher = new MediaMetadataRefreshWatcher(K7HubClient, InvokeAsync);
    }

    protected override async Task OnParametersSetAsync()
    {
        if (Guid.TryParse(Id, out var mediaId))
        {
            _metadataRefreshWatcher?.Watch(
                mediaId,
                () => LoadArtistAsync(isBackgroundRefresh: true),
                () => LoadArtistAsync(isPicturesRefresh: true));
        }

        await LoadArtistAsync();
    }

    private async Task LoadArtistAsync(bool isBackgroundRefresh = false, bool isPicturesRefresh = false)
    {
        var whole = !isBackgroundRefresh && !isPicturesRefresh;

        // Another artist may be asked for before this one answers: only the latest is shown.
        var version = whole ? ++_loadVersion : _loadVersion;
        if (whole)
        {
            _loading = true;
            _loadFailed = false;
            // What an earlier visit showed; never the picture of another artist.
            (_backdropUrl, _backdropHighResUrl) = (MediaBackdropMemory.Find(Id), null);
            _dominantColor = MediaBackdropMemory.FindColor(Id);
        }

        // An address that names no artist is an artist the server does not have.
        if (!Guid.TryParse(Id, out var artistId))
        {
            _artist = null;
            _loading = false;
            return;
        }

        try
        {
            await ReadArtistAsync(artistId, version, isBackgroundRefresh, isPicturesRefresh);
        }
        catch (HttpRequestException)
        {
            // A refresh that fails leaves what the page shows. A first read that fails has
            // nothing to show, and says so with a way to try again.
            if (whole && version == _loadVersion)
            {
                _artist = null;
                _loadFailed = true;
            }
        }

        if (whole && version == _loadVersion)
            _loading = false;
    }

    private async Task ReadArtistAsync(Guid artistId, int version, bool isBackgroundRefresh, bool isPicturesRefresh)
    {
        if (!isBackgroundRefresh && !isPicturesRefresh)
        {
            _canRate = await FeatureAccess.HasCapabilityAsync(Capability.CanRate);
            var role = await FeatureAccess.GetRoleAsync();
            _isAdmin = role == Roles.Administrator;
            _canReportIssues = await IssueAccess.CanReportAsync();
        }

        var media = await k7ServerService.GetMediaAsync(
            artistId,
            bypassCache: isBackgroundRefresh || isPicturesRefresh);
        if (version != _loadVersion)
            return;

        if (media is not MusicArtistDto && !isBackgroundRefresh && !isPicturesRefresh)
            _artist = null;

        if (media is MusicArtistDto artist)
        {
            _artist = artist;
            _artistUserRating = GetUserRating(artist.Ratings);

            ApplyArtistPictures(artist, isPicturesRefresh ? DateTimeOffset.UtcNow : artist.LastMetadataRefreshedAt, isPicturesRefresh);
            if (!isPicturesRefresh)
                MediaBackdropMemory.Remember(Id, _backdropUrl, _dominantColor);

            // The picture does not wait for the tracks and the similar artists.
            StateHasChanged();

            if (isPicturesRefresh)
            {
                var pictureCacheVersion = DateTimeOffset.UtcNow;
                _albums = (artist.Albums ?? [])
                    .OrderByDescending(a => a.ReleaseDate)
                    .Select(album => MapAlbumCard(album, pictureCacheVersion))
                    .ToList();

                StateHasChanged();
                return;
            }

            var albums = (artist.Albums ?? [])
                .OrderByDescending(a => a.ReleaseDate)
                .ToList();

            _albums = albums
                .Select(album => MapAlbumCard(album))
                .ToList();

            var topTracks = await k7ServerService.GetArtistTopTracksAsync(artistId);
            _topTracks = topTracks
                .Where(track => track.IndexedFileId.HasValue)
                .Select(track => new TopTrackViewModel(BuildQueueItem(MapTrack(track))))
                .ToList();

            var allTracksResult = await k7ServerService.GetLiteMediasAsync(new GetMediasWithPaginationQuery
            {
                MediaTypes = [MediaType.MusicTrack],
                ArtistIds = [artistId],
                OrderBy = [MediaOrderingOption.TitleAsc],
                PageNumber = 1,
                PageSize = 500
            });

            _tracks = (allTracksResult?.Items ?? [])
                .OfType<LiteMusicTrackDto>()
                .Select(MapTrack)
                .ToList();

            if (_topTracks.Count == 0 && _tracks.Count > 0)
                _topTracks = BuildQueueItems().Take(TopTracks.MaxCount).Select(track => new TopTrackViewModel(track)).ToList();

            _members = (artist.PersonRoles ?? [])
                .OfType<LiteMusicArtistRoleDto>()
                .Where(r => r.Person is not null)
                .OrderBy(r => r.Order ?? int.MaxValue)
                .Cast<LitePersonRoleDto>()
                .ToList();

            await LoadSimilarArtistsAsync(artist.Id);
        }

        if (isBackgroundRefresh && media is MusicArtistDto)
            Snackbar.Add(S["RefreshMetadataCompleted"], K7Severity.Success);

        StateHasChanged();
    }

    public async ValueTask DisposeAsync()
    {
        _metadataRefreshWatcher?.Dispose();
    }

    private void ApplyArtistPictures(MusicArtistDto artist, DateTimeOffset? cacheVersion, bool isPicturesRefresh)
    {
        var portraitPicture = artist.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Poster)
            ?? artist.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Cover)
            ?? artist.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Portrait);
        var portraitUri = apiClient.GetAbsoluteUri(
            portraitPicture?.GetUri(MetadataPictureSize.Medium)?.OriginalString)?.AbsoluteUri;
        _portraitUrl = MediaPictureUrlHelper.WithCacheBuster(portraitUri, cacheVersion);

        // An artist the server has no wide picture of keeps its portrait behind the page.
        var backdropPicture = artist.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Backdrop);
        (_backdropUrl, _backdropHighResUrl) = backdropPicture is null
            ? (_portraitUrl, null)
            : MetadataPictureDisplayHelper.ResolveAdaptiveBackdropUrls(
                backdropPicture,
                apiClient,
                isPicturesRefresh ? cacheVersion : null);
        _dominantColor = backdropPicture?.DominantColor ?? portraitPicture?.DominantColor;
    }

    private async Task LoadSimilarArtistsAsync(Guid artistId)
    {
        _similarArtists = [];
        _musicIntelligenceAvailable = false;
        try
        {
            var status = await ServerPreferences.GetMusicIntelligenceStatusAsync();
            _musicIntelligenceAvailable = status.IsAvailable;

            // Asked even without music intelligence: the server then falls back to Last.fm
            // when it is configured, and returns nothing otherwise.
            var similar = await k7ServerService.GetSimilarMusicArtistsAsync(artistId);
            _similarArtists = similar
                .Select(MapArtistCard)
                .ToList();
        }
        catch
        {
            _similarArtists = [];
        }
    }

    private async Task NavigateToSimilarArtistsAsync()
    {
        if (_artist is null || !_musicIntelligenceAvailable)
            return;

        var groups = await LibraryService.GetLibraryGroupsAsync();
        var groupId = LibraryGroupBrowseNavigationHelper.ResolveGroupId(
            groups,
            libraryId: null,
            LibraryMediaType.Music);
        if (groupId is null)
            return;

        NavigationManager.NavigateTo(
            LibraryGroupBrowseNavigationHelper.BuildBrowseUrl(
                groupId.Value,
                new LibraryGroupBrowseUrlState(
                    MediaType: MediaType.MusicArtist,
                    IntelligentSearch: new IntelligentSearchRequest(
                        IntelligentSearchKind.SimilarArtists,
                        _artist.Title ?? string.Empty,
                        _artist.Id))));
    }

    private MediaCardViewModel MapAlbumCard(MusicAlbumDto album, DateTimeOffset? pictureCacheVersion = null)
    {
        var coverUri = apiClient.GetAbsoluteUri(
            (album.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Cover)
                ?? album.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Poster))?
                .GetUri(MetadataPictureSize.Medium)?.OriginalString)?.AbsoluteUri;

        return new MediaCardViewModel
        {
            Id = album.Id.ToString(),
            Kind = MediaCardKind.Cover,
            MediaType = MediaType.MusicAlbum,
            Title = album.Title,
            AdditionalInformations = album.ReleaseDate?.Year.ToString(),
            PictureUrl = pictureCacheVersion is null
                ? coverUri
                : MediaPictureUrlHelper.WithCacheBuster(coverUri, pictureCacheVersion),
            UserRating = GetUserRating(album.Ratings)
        };
    }

    private MediaCardViewModel MapArtistCard(LiteMusicArtistDto artist) => new()
    {
        Id = artist.Id.ToString(),
        Kind = MediaCardKind.Cover,
        MediaType = MediaType.MusicArtist,
        Title = artist.Title,
        AdditionalInformations = MusicIntelligenceScoreFormatter.Format(
            artist.IntelligenceScore,
            artist.IntelligenceScoreMetric),
        PictureUrl = apiClient.GetAbsoluteUri(
            (artist.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Poster)
                ?? artist.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Cover))?
                .GetUri(MetadataPictureSize.Small)?.OriginalString)?.AbsoluteUri,
        UserRating = artist.UserRating
    };

    private List<TrackViewModel> MapTracks(IEnumerable<LiteMusicTrackDto> tracks) =>
        tracks.Select(MapTrack).ToList();

    private TrackViewModel MapTrack(LiteMusicTrackDto track) => new()
    {
        Id = track.Id,
        IndexedFileId = track.IndexedFileId,
        Title = track.Title ?? S["Untitled"],
        AlbumTitle = track.AlbumTitle,
        AlbumId = track.AlbumId,
        ArtistId = track.ArtistId ?? _artist?.Id,
        Genre = track.Genre,
        CoverUrl = apiClient.GetAbsoluteUri(
            (track.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Cover)
                ?? track.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Poster))?
                .GetUri(MetadataPictureSize.Medium)?.OriginalString)?.AbsoluteUri,
        Duration = track.Duration ?? 0,
        UserRating = track.UserRating,
        IsPlaying = Audio.CurrentTrack?.MediaId == track.Id
    };

    private AudioQueueItem BuildQueueItem(TrackViewModel track) => new()
    {
        IndexedFileId = track.IndexedFileId ?? Guid.Empty,
        MediaId = track.Id,
        Title = track.Title,
        Artist = _artist?.Title,
        ArtistId = track.ArtistId,
        AlbumId = track.AlbumId,
        AlbumTitle = track.AlbumTitle,
        Genre = track.Genre,
        CoverUrl = track.CoverUrl,
        Duration = track.Duration,
        UserRating = track.UserRating
    };

    // The ranking first: the rest of the tracks of the artist is not what was asked for.
    private Task PlayTopTrackAsync(TopTrackViewModel track) =>
        Audio.PlayTracksAsync(
            _topTracks.Select(t => t.Track).ToList(),
            Math.Max(0, _topTracks.IndexOf(track)),
            sourceKind: MusicSessionSourceKind.Artist,
            sourceId: _artist?.Id);

    private async Task PlayAll()
    {
        var queueItems = BuildQueueItems();
        if (queueItems.Count > 0)
            await Audio.PlayTracksAsync(queueItems, 0, sourceKind: MusicSessionSourceKind.Artist, sourceId: _artist?.Id);
    }

    private async Task ShuffleAll()
    {
        var queueItems = BuildQueueItems();
        if (queueItems.Count > 0)
            await Audio.PlayShuffledAsync(queueItems, sourceKind: MusicSessionSourceKind.Artist, sourceId: _artist?.Id);
    }


    private List<AudioQueueItem> BuildQueueItems()
    {
        return _tracks
            .Where(t => t.IndexedFileId.HasValue)
            .Select(t => new AudioQueueItem
            {
                IndexedFileId = t.IndexedFileId!.Value,
                MediaId = t.Id,
                Title = t.Title,
                Artist = _artist?.Title,
                ArtistId = t.ArtistId,
                AlbumId = t.AlbumId,
                AlbumTitle = t.AlbumTitle,
                CoverUrl = t.CoverUrl,
                Duration = t.Duration
            }).ToList();
    }

    private IReadOnlyList<DownloadRequest> GetDownloadRequests()
    {
        return _tracks
            .Where(t => t.IndexedFileId.HasValue)
            .Select(t => new DownloadRequest
            {
                IndexedFileId = t.IndexedFileId!.Value,
                MediaId = t.Id,
                Title = t.Title,
                Artist = _artist?.Title,
                AlbumTitle = t.AlbumTitle,
                CoverUrl = t.CoverUrl,
                MediaType = MediaType.MusicTrack,
                IsCacheItem = false
            })
            .ToList();
    }

    private static string FormatFormationDate(DateOnly date) =>
        date is { Month: 1, Day: 1 } ? date.Year.ToString() : date.ToString("d");

    private static string FormatTime(double seconds)
    {
        if (seconds <= 0) return "";
        var ts = TimeSpan.FromSeconds(seconds);
        return ts.Hours > 0
            ? $"{ts.Hours:0}:{ts.Minutes:00}:{ts.Seconds:00}"
            : $"{ts.Minutes:0}:{ts.Seconds:00}";
    }

    private async Task RefreshMetadataAsync()
    {
        if (_artist is null) return;
        try
        {
            await k7ServerService.RefreshMediaMetadataAsync(_artist.Id);
            Snackbar.Add(L["RefreshMetadataSent"], K7Severity.Success);
        }
        catch (Exception ex)
        {
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
        }
    }

    private async Task OpenEditMetadataDialogAsync()
    {
        if (_artist is null) return;

        var parameters = new K7DialogParameters<EditMetadataDialog>
        {
            { x => x.Media, _artist }
        };

        var options = new K7DialogOptions { CloseOnEscapeKey = true, MaxWidth = K7DialogMaxWidth.Large, FullWidth = true };
        var dialog = await DialogService.ShowAsync<EditMetadataDialog>(L["EditMetadata"], parameters, options);
        var result = await dialog.Result;

        if (result is { Canceled: false })
        {
            var media = await k7ServerService.GetMediaAsync(Guid.Parse(Id));
            if (media is MusicArtistDto artist)
            {
                _artist = artist;

                // The pictures may be among what was edited.
                ApplyArtistPictures(artist, DateTimeOffset.UtcNow, isPicturesRefresh: true);
            }
        }
    }

    private static int? GetUserRating(IReadOnlyList<RatingDto>? ratings) =>
        ratings?.FirstOrDefault(r => r.Source == RatingSource.LocalUser)?.Value is double value
            ? (int)value
            : null;

    internal sealed record TrackViewModel
    {
        public Guid Id { get; init; }
        public Guid? IndexedFileId { get; init; }
        public required string Title { get; init; }
        public string? AlbumTitle { get; init; }
        public Guid AlbumId { get; init; }
        public Guid? ArtistId { get; init; }
        public string? Genre { get; init; }
        public string? CoverUrl { get; init; }
        public double Duration { get; init; }
        public int? UserRating { get; init; }
        public bool IsPlaying { get; init; }
    }
}
