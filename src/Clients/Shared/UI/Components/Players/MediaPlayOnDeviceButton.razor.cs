using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Entities.Metadatas.Files;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Players;

public partial class MediaPlayOnDeviceButton
{
    [Inject] private RemotePlaybackLauncher RemotePlayback { get; set; } = default!;
    [Inject] private ICastOrchestrationService CastOrchestration { get; set; } = default!;

    [Parameter] public Guid IndexedFileId { get; set; }
    [Parameter] public Guid? MediaId { get; set; }
    [Parameter] public string? Title { get; set; }
    [Parameter] public string? CoverUrl { get; set; }
    [Parameter] public string? ThumbnailsUrl { get; set; }
    [Parameter] public IReadOnlyList<ChapterMarkerDto>? Chapters { get; set; }
    /// <summary>Tracks the user picked on the page. Null lets the server apply the remembered
    /// tracks and the language preferences.</summary>
    [Parameter] public int? AudioTrackIndex { get; set; }
    [Parameter] public int? SubtitleTrackIndex { get; set; }
    [Parameter] public double? Duration { get; set; }
    [Parameter] public double? StartPosition { get; set; }
    [Parameter] public bool IsAudio { get; set; }
    [Parameter] public string? Artist { get; set; }
    [Parameter] public string? AlbumTitle { get; set; }
    [Parameter] public string? ButtonClass { get; set; }

    /// <summary>Casts straight from the media page: no local playback is started first.</summary>
    private Task<bool> CastToDeviceAsync(CastDeviceInfo device)
    {
        if (IndexedFileId == Guid.Empty)
            return Task.FromResult(false);

        return CastOrchestration.CastMediaAsync(device, new CastMediaItem
        {
            IndexedFileId = IndexedFileId,
            MediaId = MediaId,
            IsAudio = IsAudio,
            Title = Title,
            Artist = Artist,
            AlbumTitle = AlbumTitle,
            CoverUrl = CoverUrl,
            ThumbnailsUrl = ThumbnailsUrl,
            Chapters = Chapters,
            AudioTrackIndex = AudioTrackIndex,
            SubtitleTrackIndex = SubtitleTrackIndex,
            Duration = Duration,
            StartPosition = StartPosition is > 0 ? StartPosition : null
        });
    }

    private Task OnRemoteDeviceSelected(ConnectedDeviceDto device)
    {
        if (IndexedFileId == Guid.Empty)
            return Task.CompletedTask;

        var request = new RemotePlaybackRequestDto
        {
            IndexedFileId = IndexedFileId,
            StartPosition = StartPosition is > 0 ? StartPosition : null,
            IsAudio = IsAudio,
            MediaId = MediaId,
            Title = Title,
            Artist = Artist,
            AlbumTitle = AlbumTitle,
            CoverUrl = CoverUrl,
            Duration = Duration
        };

        return RemotePlayback.PlayOnDeviceAsync(device, request);
    }
}
