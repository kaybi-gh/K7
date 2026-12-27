using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Dtos.Requests;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Players;

public partial class TrackContextMenu : IDisposable
{
    [Parameter, EditorRequired]
    public required AudioQueueItem Track { get; set; }

    [Parameter]
    public int? UserRating { get; set; }

    [Parameter]
    public EventCallback OnMetadataChanged { get; set; }

    /// <summary>Takes the track out of the list it is shown in (a playlist).</summary>
    [Parameter]
    public EventCallback OnRemove { get; set; }

    [Inject] private IMusicRadioPlaybackService MusicRadio { get; set; } = default!;

    private readonly Guid _menuOwnerId = Guid.NewGuid();
    private ElementReference _triggerRef;
    private bool _menuOpen;
    private bool _canRate;
    private bool _canEditMetadata;
    private bool _musicIntelligenceAvailable;
    private bool _capsLoaded;

    protected override void OnInitialized() =>
        ContextMenuService.Changed += OnContextMenuServiceChanged;

    private void OnContextMenuServiceChanged()
    {
        var open = ContextMenuService.Current?.OwnerId == _menuOwnerId;
        if (open == _menuOpen)
            return;

        _menuOpen = open;
        InvokeAsync(StateHasChanged);
    }

    private async Task OpenSharedMenuAsync()
    {
        if (!_capsLoaded)
        {
            var caps = await MediaCardMenuCapabilities.GetAsync(FeatureAccess);
            _canRate = caps.CanRate;
            _canEditMetadata = caps.CanEditMetadata;
            _musicIntelligenceAvailable = await MusicIntelligenceAvailabilityCache.GetAsync(ServerPreferences);
            _capsLoaded = true;
        }

        ContextMenuService.Open(new MediaCardContextMenuRequest
        {
            OwnerId = _menuOwnerId,
            Anchor = _triggerRef,
            AnchorKind = MediaCardContextMenuAnchorKind.Activator,
            Title = Track.Title,
            Subtitle = Subtitle,
            HeaderActions = ShareAction,
            Content = MenuContent
        });
    }

    private IReadOnlyList<MediaCardRelatedLink> RelatedLinks => MediaCardRelatedMenu.Visible(
        MediaCardRelatedLinks.Build(
            albumId: Track.AlbumId,
            artistId: Track.ArtistId,
            albumTitle: Track.AlbumTitle,
            artistName: Track.Artist),
        CurrentPath());

    private string Subtitle =>
        string.Join(" \u00b7 ", new[] { Track.Artist, Track.AlbumTitle }.Where(part => !string.IsNullOrEmpty(part)));

    private string CurrentPath()
    {
        var relative = NavigationManager.ToBaseRelativePath(NavigationManager.Uri);
        var cut = relative.IndexOfAny(['?', '#']);
        if (cut >= 0)
            relative = relative[..cut];

        return "/" + relative.Trim('/');
    }

    private void PlayNext()
    {
        Audio.AddToQueueNext(Track);
        Snackbar.Add(string.Format(L["PlayNextSnackbar"], Track.Title), K7Severity.Info);
    }

    private void AddToQueue()
    {
        Audio.AddToQueue(Track);
        Snackbar.Add(string.Format(L["AddedToQueueSnackbar"], Track.Title), K7Severity.Info);
    }

    private async Task RadioSonic()
    {
        await PlayServerRadioAsync(
            MusicRadioType.Sonic,
            string.Format(L["RadioSonicSnackbar"], Track.Title),
            seedTrackId: Track.MediaId);
    }

    private async Task RadioArtist()
    {
        if (Track.ArtistId is null)
            return;

        await PlayServerRadioAsync(
            MusicRadioType.Artist,
            string.Format(L["RadioArtistSnackbar"], Track.Artist),
            seedArtistId: Track.ArtistId);
    }

    private async Task RadioGenre()
    {
        if (string.IsNullOrEmpty(Track.Genre))
            return;

        await PlayServerRadioAsync(
            MusicRadioType.Genre,
            string.Format(L["RadioGenreSnackbar"], Track.Genre),
            genre: Track.Genre);
    }

    private async Task PlayServerRadioAsync(
        MusicRadioType radioType,
        string radioTitle,
        Guid? seedTrackId = null,
        Guid? seedArtistId = null,
        string? genre = null)
    {
        var started = await MusicRadio.StartAsync(new MusicRadioRequest
        {
            RadioType = radioType.ToString(),
            Title = radioTitle,
            SeedTrackId = seedTrackId,
            SeedArtistId = seedArtistId,
            Genre = genre
        });

        if (!started)
        {
            Snackbar.Add(L["RadioEmpty"], K7Severity.Warning);
            return;
        }

        Snackbar.Add(radioTitle, K7Severity.Info);
    }

    private AudioQueueItem ToQueueItem(LiteMusicTrackDto t) => new()
    {
        IndexedFileId = t.IndexedFileId!.Value,
        MediaId = t.Id,
        Title = t.Title ?? S["Untitled"],
        Artist = t.ArtistName,
        AlbumTitle = t.AlbumTitle,
        ArtistId = t.ArtistId,
        Genre = t.Genre,
        CoverUrl = ApiClient.GetAbsoluteUri(
            (t.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Cover)
                ?? t.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Poster))?
                .GetUri(MetadataPictureSize.Small)?.OriginalString)?.AbsoluteUri,
        Duration = t.Duration
    };

    private async Task OpenEditMetadataAsync()
    {
        ContextMenuService.Close();
        try
        {
            var media = await K7ServerService.GetMediaAsync(Track.MediaId);
            if (media is not MusicTrackDto track)
            {
                Snackbar.Add(L["EditMetadataError"], K7Severity.Error);
                return;
            }

            var parameters = new K7DialogParameters<Dialogs.EditMetadataDialog>
            {
                { x => x.Media, track }
            };
            var options = new K7DialogOptions
            {
                CloseOnEscapeKey = true,
                MaxWidth = K7DialogMaxWidth.Medium,
                FullWidth = true
            };
            var dialog = await DialogService.ShowAsync<Dialogs.EditMetadataDialog>(L["EditMetadata"], parameters, options);
            var result = await dialog.Result;
            if (result is { Canceled: false } && OnMetadataChanged.HasDelegate)
                await OnMetadataChanged.InvokeAsync();
        }
        catch
        {
            Snackbar.Add(L["EditMetadataError"], K7Severity.Error);
        }
    }

    private async Task DownloadOffline()
    {
        await DownloadManager.EnqueueAsync(new DownloadRequest
        {
            IndexedFileId = Track.IndexedFileId,
            MediaId = Track.MediaId,
            Title = Track.Title,
            Artist = Track.Artist,
            AlbumTitle = Track.AlbumTitle,
            CoverUrl = Track.CoverUrl,
            MediaType = MediaType.MusicTrack,
            IsCacheItem = false
        });
        Snackbar.Add(string.Format(L["DownloadQueued"], Track.Title), K7Severity.Info);
    }

    public void Dispose()
    {
        ContextMenuService.Changed -= OnContextMenuServiceChanged;
        if (_menuOpen)
            ContextMenuService.Close();
    }
}
