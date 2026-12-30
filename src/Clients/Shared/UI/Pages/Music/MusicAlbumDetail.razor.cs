using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Enums;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Pages.Music;

public partial class MusicAlbumDetail : IDisposable
{
    [Parameter]
    public required string Id { get; set; }

    [Inject]
    private IAudioPlayerService Audio { get; set; } = default!;

    [Inject]
    private IK7DialogService DialogService { get; set; } = default!;

    [Inject]
    private IK7Snackbar Snackbar { get; set; } = default!;

    [Inject]
    private NavigationManager NavigationManager { get; set; } = default!;

    [Inject]
    private ILibraryService LibraryService { get; set; } = default!;

    [Inject]
    private IFeatureAccessService FeatureAccess { get; set; } = default!;

    [Inject]
    private K7HubClient K7HubClient { get; set; } = default!;

    [Inject]
    private IJSRuntime JSRuntime { get; set; } = default!;

    private MusicAlbumDto? _album;
    private string? _coverUrl;
    private string? _coverDominantColor;
    private List<ArtistInfo> _artists = [];
    private List<TrackViewModel> _tracks = [];
    private SortedDictionary<int, List<TrackViewModel>> _tracksByDisc = [];
    private int _trackCount;
    private double _totalDuration;
    private bool _loading = true;
    private bool _canRate;
    private bool _isAdmin;
    private bool _canReportIssues;
    private int? _albumUserRating;
    private Guid? _libraryGroupId;
    private MediaReviewsSection? _reviewsSection;
    private MediaMetadataRefreshWatcher? _metadataRefreshWatcher;
    private string? _focusTrackFragment;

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
                () => LoadAlbumAsync(isBackgroundRefresh: true),
                () => LoadAlbumAsync(isPicturesRefresh: true));
        }

        await LoadAlbumAsync();
    }

    private async Task LoadAlbumAsync(bool isBackgroundRefresh = false, bool isPicturesRefresh = false)
    {
        if (!isBackgroundRefresh && !isPicturesRefresh)
        {
            _loading = true;
            // The cover its card already showed, if any; never the one of another album.
            (_coverUrl, _coverDominantColor) = (MediaBackdropMemory.Find(Id), MediaBackdropMemory.FindColor(Id));
        }

        if (!isBackgroundRefresh && !isPicturesRefresh)
        {
            _canRate = await FeatureAccess.HasCapabilityAsync(Capability.CanRate);
            var role = await FeatureAccess.GetRoleAsync();
            _isAdmin = role == K7.Server.Domain.Constants.Roles.Administrator;
            _canReportIssues = await IssueAccess.CanReportAsync();
        }

        var media = await k7ServerService.GetMediaAsync(
            Guid.Parse(Id),
            bypassCache: isBackgroundRefresh || isPicturesRefresh);
        if (media is MusicAlbumDto album)
        {
            _album = album;
            _albumUserRating = GetUserRating(album.Ratings);

            ApplyAlbumCover(album, isPicturesRefresh ? DateTimeOffset.UtcNow : album.LastMetadataRefreshedAt);

            if (isPicturesRefresh)
            {
                _tracks = _tracks
                    .Select(t => t with { CoverUrl = _coverUrl, CoverDominantColor = _coverDominantColor })
                    .ToList();
                _tracksByDisc = new SortedDictionary<int, List<TrackViewModel>>(
                    _tracks.GroupBy(t => t.DiscNumber).ToDictionary(g => g.Key, g => g.ToList()));

                StateHasChanged();
                return;
            }

            _artists = album.ArtistId.HasValue
                ? [new ArtistInfo(album.ArtistId.Value, album.ArtistName ?? S["UnknownArtist"])]
                : [];

            var artistName = album.ArtistName;

            _tracks = (album.Tracks ?? [])
                .OrderBy(t => t.DiscNumber is null or < 1 ? 1 : t.DiscNumber.Value)
                .ThenBy(t => t.TrackNumber)
                .Select(t =>
                {
                    var guestCredits = (t.ArtistCredits ?? [])
                        .Where(c => c.IsGuest)
                        .Select(c => new ArtistInfo(c.ArtistId, c.ArtistName))
                        .ToList();

                    return new TrackViewModel
                    {
                        Id = t.Id,
                        IndexedFileId = t.IndexedFileId,
                        RemoteIndexedFileId = t.RemoteIndexedFileId,
                        Title = t.Title ?? S["Untitled"],
                        TrackNumber = t.TrackNumber,
                        ArtistName = artistName,
                        ArtistId = album.ArtistId,
                        FeaturedArtists = guestCredits.Count > 0 ? guestCredits : null,
                        Genre = album.Genres?.FirstOrDefault(),
                        CoverUrl = _coverUrl,
                        CoverDominantColor = _coverDominantColor,
                        Duration = t.Duration ?? 0,
                        DiscNumber = t.DiscNumber is null or < 1 ? 1 : t.DiscNumber.Value,
                        UserRating = t.UserRating,
                        LoudnessLufs = t.LoudnessLufs,
                        FadeInDuration = t.FadeInDuration,
                        FadeOutDuration = t.FadeOutDuration,
                        ReplayGainTrackGain = t.ReplayGainTrackGain,
                        IsPlaying = Audio.CurrentTrack?.MediaId == t.Id
                    };
                })
                .ToList();

            _tracksByDisc = new SortedDictionary<int, List<TrackViewModel>>(
                _tracks.GroupBy(t => t.DiscNumber).ToDictionary(g => g.Key, g => g.ToList()));

            _trackCount = _tracks.Count;
            _totalDuration = _tracks.Sum(t => t.Duration);

            await ResolveLibraryGroupIdAsync();

            if (!isBackgroundRefresh && !isPicturesRefresh)
            {
                var uri = NavigationManager.ToAbsoluteUri(NavigationManager.Uri);
                _focusTrackFragment = !string.IsNullOrEmpty(uri.Fragment) ? uri.Fragment : null;
            }
        }
        else
        {
            _libraryGroupId = null;
        }

        if (!isBackgroundRefresh && !isPicturesRefresh)
            _loading = false;

        if (isBackgroundRefresh && media is MusicAlbumDto)
            Snackbar.Add(S["RefreshMetadataCompleted"], K7Severity.Success);

        StateHasChanged();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (_focusTrackFragment is null || _loading)
            return;

        var elementId = _focusTrackFragment.TrimStart('#');
        _focusTrackFragment = null;

        try
        {
            await JSRuntime.InvokeVoidAsync("K7.scrollToElement", elementId);
            await JSRuntime.InvokeVoidAsync("K7.focusById", elementId);
        }
        catch (Exception ex) when (ex is JSException or InvalidOperationException or JSDisconnectedException)
        {
        }
    }

    public void Dispose()
    {
        _metadataRefreshWatcher?.Dispose();
    }

    private async Task PlayAll()
    {
        var queueItems = BuildQueueItems();
        if (queueItems.Count > 0)
            await Audio.PlayTracksAsync(queueItems, 0, sourceKind: MusicSessionSourceKind.Album, sourceId: _album?.Id);
    }

    private async Task ShuffleAll()
    {
        var queueItems = BuildQueueItems();
        if (queueItems.Count > 0)
            await Audio.PlayShuffledAsync(queueItems, sourceKind: MusicSessionSourceKind.Album, sourceId: _album?.Id);
    }

    private IEnumerable<string> AlbumGenres => _album?.Genres?.Take(2) ?? [];

    private string FactsText => string.Join(", ", new[]
    {
        _album?.ReleaseDate?.Year.ToString(),
        _trackCount > 0 ? string.Format(L["TrackCount"], _trackCount) : null,
        _totalDuration > 0 ? FormatTotalDuration(_totalDuration) : null
    }.Where(fact => fact is not null));

    private string? RatingText => _albumUserRating is > 0 and { } rating ? RatingStarValue.FormatStarsLabel(rating) : null;

    /// <summary>The artist of a line says something only when it is not the one of the album.</summary>
    private bool ShowsArtist(TrackViewModel track) =>
        !string.IsNullOrEmpty(track.ArtistName) && !_artists.Any(a => a.Id == track.ArtistId || a.Name == track.ArtistName);

    private async Task PlayTrackAsync(TrackViewModel track)
    {
        var queueItems = BuildQueueItems();
        var index = queueItems.FindIndex(q => q.MediaId == track.Id);
        await Audio.PlayTracksAsync(queueItems, index >= 0 ? index : 0, sourceKind: MusicSessionSourceKind.Album, sourceId: _album?.Id);
    }

    private List<AudioQueueItem> BuildQueueItems()
    {
        return _tracks
            .Where(t => t.IndexedFileId.HasValue || t.RemoteIndexedFileId.HasValue)
            .Select(BuildQueueItem)
            .ToList();
    }

    private AudioQueueItem BuildQueueItem(TrackViewModel t)
    {
        return new AudioQueueItem
        {
            IndexedFileId = t.IndexedFileId ?? Guid.Empty,
            RemoteIndexedFileId = t.RemoteIndexedFileId,
            MediaId = t.Id,
            Title = t.Title,
            Artist = t.ArtistName,
            ArtistId = t.ArtistId,
            AlbumId = _album?.Id,
            AlbumTitle = _album?.Title,
            Genre = t.Genre,
            CoverUrl = t.CoverUrl,
            CoverDominantColor = t.CoverDominantColor,
            Duration = t.Duration,
            UserRating = t.UserRating,
            Bpm = t.Bpm,
            MusicalKey = t.MusicalKey,
            Energy = t.Energy,
            LoudnessLufs = t.LoudnessLufs,
            FadeInDuration = t.FadeInDuration,
            FadeOutDuration = t.FadeOutDuration,
            ReplayGainTrackGain = t.ReplayGainTrackGain
        };
    }

    private static string FormatTime(double seconds)
    {
        if (seconds <= 0) return "";
        var ts = TimeSpan.FromSeconds(seconds);
        return ts.Hours > 0
            ? $"{ts.Hours:0}:{ts.Minutes:00}:{ts.Seconds:00}"
            : $"{ts.Minutes:0}:{ts.Seconds:00}";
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
                Artist = t.ArtistName,
                AlbumTitle = _album?.Title,
                CoverUrl = t.CoverUrl,
                MediaType = MediaType.MusicTrack,
                IsCacheItem = false
            })
            .ToList();
    }

    private static string FormatTotalDuration(double totalSeconds)
    {
        var ts = TimeSpan.FromSeconds(totalSeconds);
        if (ts.TotalHours >= 1)
            return $"{(int)ts.TotalHours} h {ts.Minutes:00} min";
        return $"{ts.Minutes} min";
    }

    internal sealed record ArtistInfo(Guid Id, string Name);

    private async Task OpenMediaReIdentifyDialogAsync()
    {
        if (_album is null) return;

        // Album.IndexedFiles is often empty (files live on tracks): fetch a sample track for path / search defaults.
        var sampleFiles = await ResolveAlbumSampleIndexedFilesAsync();

        var tagIdentification = sampleFiles?
            .Select(f => f.Identification)
            .FirstOrDefault(i => i is not null);
        var albumTitle = FirstNonEmpty(tagIdentification?.AlbumName, tagIdentification?.Title, _album.Title);
        var artistName = FirstNonEmpty(tagIdentification?.ArtistName, _album.ArtistName);

        var currentExternalId = _album.ExternalIds?
            .FirstOrDefault(e => string.Equals(e.ProviderName, "musicbrainz", StringComparison.OrdinalIgnoreCase))
            ?.Value;

        var parameters = new K7DialogParameters<ReIdentifyDialog>
        {
            { x => x.MediaId, _album.Id },
            { x => x.InitialSearchArtist, artistName },
            { x => x.InitialSearchAlbum, albumTitle },
            { x => x.MediaType, MediaType.MusicAlbum },
            { x => x.LibraryId, GetLibraryIdForReIdentify() },
            { x => x.SourcePath, ReIdentifySearchDefaultsHelper.ResolveSourcePath(sampleFiles, MediaType.MusicAlbum) },
            { x => x.CurrentExternalId, currentExternalId },
            { x => x.CurrentProvider, string.IsNullOrWhiteSpace(currentExternalId) ? null : "musicbrainz" }
        };

        var options = new K7DialogOptions { CloseOnEscapeKey = true, MaxWidth = K7DialogMaxWidth.Medium, FullWidth = true };
        var dialog = await DialogService.ShowAsync<ReIdentifyDialog>(L["ReIdentifyMediaDialogTitle"], parameters, options);
        var result = await dialog.Result;

        if (result is { Canceled: false })
        {
            Snackbar.Add(L["ReIdentifyMediaSent"], K7Severity.Success);
            await NavigationHistoryHelper.NavigateBackOrHomeAsync(JSRuntime, NavigationManager);
        }
    }

    /// <summary>
    /// Files are attached to tracks, not the album. Load the first track with a local file
    /// so the re-identify dialog can show a sample path.
    /// </summary>
    private async Task<IReadOnlyList<IndexedFileDto>?> ResolveAlbumSampleIndexedFilesAsync()
    {
        if (_album?.IndexedFiles is { Count: > 0 } existing)
            return existing;

        var trackId = _tracks
            .Where(t => t.IndexedFileId.HasValue)
            .OrderBy(t => t.DiscNumber)
            .ThenBy(t => t.TrackNumber)
            .Select(t => (Guid?)t.Id)
            .FirstOrDefault();
        if (trackId is null)
            return _album?.IndexedFiles;

        try
        {
            if (await k7ServerService.GetMediaAsync(trackId.Value) is MusicTrackDto track
                && track.IndexedFiles is { Count: > 0 } files)
            {
                return files;
            }
        }
        catch
        {
            // Non-critical: dialog still opens without source path context.
        }

        return _album?.IndexedFiles;
    }

    private Guid? GetLibraryIdForReIdentify()
    {
        if (_album?.LibraryId is { } libraryId)
            return libraryId;

        return _album?.IndexedFiles?.FirstOrDefault()?.LibraryId;
    }

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

    private async Task RefreshMetadataAsync()
    {
        if (_album is null) return;
        try
        {
            await k7ServerService.RefreshMediaMetadataAsync(_album.Id);
            Snackbar.Add(L["RefreshMetadataSent"], K7Severity.Success);
        }
        catch (Exception ex)
        {
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
        }
    }

    private async Task OpenEditMetadataDialogAsync()
    {
        if (_album is null) return;

        var parameters = new K7DialogParameters<EditMetadataDialog>
        {
            { x => x.Media, _album }
        };

        var options = new K7DialogOptions { CloseOnEscapeKey = true, MaxWidth = K7DialogMaxWidth.Large, FullWidth = true };
        var dialog = await DialogService.ShowAsync<EditMetadataDialog>(L["EditMetadata"], parameters, options);
        var result = await dialog.Result;

        if (result is { Canceled: false })
        {
            var media = await k7ServerService.GetMediaAsync(Guid.Parse(Id));
            if (media is MusicAlbumDto album)
            {
                _album = album;
            }
        }
    }

    private Task ReloadTracksAfterEditAsync() => LoadAlbumAsync(isBackgroundRefresh: true);

    private async Task ResolveLibraryGroupIdAsync()
    {
        var libraryId = _album?.IndexedFiles?.FirstOrDefault()?.LibraryId;
        var groups = await LibraryService.GetLibraryGroupsAsync();
        _libraryGroupId = LibraryGroupBrowseNavigationHelper.ResolveGroupId(
            groups,
            libraryId,
            LibraryMediaType.Music);
    }

    private void NavigateToGenre(string genre)
    {
        if (!_libraryGroupId.HasValue)
            return;

        NavigationManager.NavigateTo(
            LibraryGroupBrowseNavigationHelper.BuildBrowseUrl(
                _libraryGroupId.Value,
                genre: genre,
                mediaType: MediaType.MusicAlbum));
    }

    private async Task OpenReviewDialogAsync()
    {
        if (_album is null)
            return;

        var changed = await MediaReviewDialogHelper.OpenAsync(DialogService, ReviewDialogL, _album.Id, _album.Title);
        if (!changed)
            return;

        var media = await k7ServerService.GetMediaAsync(_album.Id);
        if (media is MusicAlbumDto album)
        {
            _album = album;
            _albumUserRating = GetUserRating(album.Ratings);
        }

        if (_reviewsSection is not null)
            await _reviewsSection.RefreshAsync();
    }

    private void ApplyAlbumCover(MusicAlbumDto album, DateTimeOffset? cacheVersion)
    {
        var coverPicture = album.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Cover)
            ?? album.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Poster);
        var coverUri = apiClient.GetAbsoluteUri(
            coverPicture?.GetUri(MetadataPictureSize.Medium)?.OriginalString)?.AbsoluteUri;
        _coverUrl = MediaPictureUrlHelper.WithCacheBuster(coverUri, cacheVersion);
        _coverDominantColor = coverPicture?.DominantColor;
    }

    private static int? GetUserRating(IReadOnlyList<RatingDto>? ratings) =>
        ratings?.FirstOrDefault(r => r.Source == RatingSource.LocalUser)?.Value is double value
            ? (int)value
            : null;

    internal sealed record TrackViewModel
    {
        public Guid Id { get; init; }
        public Guid? IndexedFileId { get; init; }
        public Guid? RemoteIndexedFileId { get; init; }
        public required string Title { get; init; }
        public int? TrackNumber { get; init; }
        public string? ArtistName { get; init; }
        public Guid? ArtistId { get; init; }
        public IReadOnlyList<ArtistInfo>? FeaturedArtists { get; init; }
        public string? Genre { get; init; }
        public string? CoverUrl { get; init; }
        public string? CoverDominantColor { get; init; }
        public double Duration { get; init; }
        public int DiscNumber { get; init; }
        public int? UserRating { get; init; }
        public double? Bpm { get; init; }
        public string? MusicalKey { get; init; }
        public double? Energy { get; init; }
        public double? LoudnessLufs { get; init; }
        public double? FadeInDuration { get; init; }
        public double? FadeOutDuration { get; init; }
        public double? ReplayGainTrackGain { get; init; }
        public bool IsPlaying { get; init; }
    }
}
