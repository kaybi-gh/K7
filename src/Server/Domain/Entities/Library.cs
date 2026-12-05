using K7.Server.Domain.Entities.Federation;

namespace K7.Server.Domain.Entities;

public class Library : BaseAuditableEntity
{
    public required string Title { get; set; }
    public required LibraryMediaType MediaType { get; set; }
    public string? RootPath { get; set; }
    public required string MetadataProviderName { get; set; }
    public required string MetadataLanguage { get; set; }
    public required string MetadataFallbackLanguage { get; set; }
    public int? MetadataRefreshIntervalDays { get; set; }
    public bool? RootPathAccessible { get; set; }

    public bool IntroDetectionEnabled { get; set; } = true;
    public bool ThemeSongGenerationEnabled { get; set; } = true;
    public bool SeekbarThumbnailGenerationEnabled { get; set; } = true;
    public bool ChapterExtractionEnabled { get; set; } = true;

    /// <summary>
    /// Extracts the text subtitle tracks to WebVTT when a file is scanned and keeps them, so
    /// playback never waits for an extraction. Off by default: it reads every video file once.
    /// </summary>
    public bool SubtitlePreExtractionEnabled { get; set; }
    public bool MusicAudioAnalysisEnabled { get; set; } = true;

    /// <summary>
    /// Allows looking up missing lyrics online. On by default: a lookup then runs when a user
    /// opens the lyrics of a track that has none. Off, the library never reaches the provider.
    /// </summary>
    public bool LyricsDownloadEnabled { get; set; } = true;

    /// <summary>
    /// Looks up missing lyrics online when a track is scanned, instead of waiting for a user to
    /// open them. Off by default: it sends the title, artist and album of every track to a
    /// third-party service. Has no effect without <see cref="LyricsDownloadEnabled"/>.
    /// </summary>
    public bool LyricsAutoDownloadEnabled { get; set; }
    public bool TranscodingEnabled { get; set; } = true;
    public bool TransmuxingEnabled { get; set; } = true;

    public bool RealtimeMonitorEnabled { get; set; } = true;
    public int AutoScanIntervalHours { get; set; } = 6;

    public required Guid LibraryGroupId { get; set; }
    public LibraryGroup? LibraryGroup { get; set; }

    public Guid? PeerServerId { get; set; }
    public PeerServer? PeerServer { get; set; }

    public IList<IndexedFile> IndexedFiles { get; set; } = [];
    public IList<LibraryScanIssue> ScanIssues { get; set; } = [];
    public IList<RemoteIndexedFile> RemoteIndexedFiles { get; set; } = [];
}
