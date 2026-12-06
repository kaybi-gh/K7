namespace K7.Server.Domain.Entities.Metadatas.Files.Tracks;

public class SubtitleFileTrack() : BaseFileTrack(FileTrackType.Subtitle)
{
    /// <summary>
    /// First <see cref="BaseFileTrack.Index"/> of the tracks read from their own file. Far above
    /// any stream index of a container, so both kinds share the index space of a video.
    /// </summary>
    public const int ExternalIndexBase = 1000;

    public Guid? VideoFileMetadataId { get; set; }
    public string? Name { get; set; }
    public string? Language { get; set; }
    public required string Codec { get; set; }

    /// <summary>
    /// True for text-based subtitles (SRT, ASS, SSA, VTT, SubRip) that can be served as WebVTT.
    /// False for bitmap-based subtitles (PGS, DVBSUB) that require burn-in.
    /// </summary>
    public bool IsTextBased { get; set; }

    /// <summary>
    /// Indicates a forced subtitle track (e.g. foreign language dialogue only).
    /// </summary>
    public bool IsForced { get; set; }

    /// <summary>
    /// Indicates a hearing-impaired / SDH subtitle track.
    /// </summary>
    public bool IsHearingImpaired { get; set; }

    public SubtitleTrackSource Source { get; set; }

    /// <summary>
    /// Path of the subtitle file holding the track when it is not a stream of the video
    /// container. Null for an embedded track.
    /// </summary>
    public string? ExternalPath { get; set; }

    /// <summary>
    /// True when the track is read from its own file: <see cref="BaseFileTrack.Index"/> is then
    /// an identifier at or above <see cref="ExternalIndexBase"/>, not a stream index of the video.
    /// </summary>
    public bool IsExternal => ExternalPath is not null;
}
