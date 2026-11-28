using System.Collections.Concurrent;
using K7.Server.Domain.Entities;

namespace K7.Server.Domain.Interfaces;

public interface ITranscodeJobManager
{
    /// <summary>
    /// Gets an existing transcode job or starts a new one for the specified parameters.
    /// When <paramref name="isAudioOnly"/> is true, creates an audio-only job keyed by audio codec and track index.
    /// When false, creates a video-only job keyed by quality and video codec.
    /// </summary>
    Task<TranscodeJob> GetOrStartJobAsync(
        Guid indexedFileId,
        string inputFilePath,
        string quality,
        string? videoCodec,
        string? audioCodec,
        int audioTrackIndex,
        bool isAudioOnly,
        Guid streamSessionId,
        CancellationToken cancellationToken = default,
        int? subtitleBurnInStreamIndex = null,
        int? audioChannels = null,
        Func<TimeSpan, TimeSpan, CancellationToken, Task>? ensureInputCoverageAsync = null);

    /// <summary>
    /// Signals that a session is still actively using this job.
    /// </summary>
    void PingJob(Guid jobId, Guid streamSessionId);

    /// <summary>
    /// Ensures that the requested segment will be generated, potentially restarting
    /// ffmpeg with seek if the gap is too large, or extending the target if reasonable.
    /// Pass <paramref name="requestedSegmentIndex"/> = -1 for init.m4s (never treat as media segment 0).
    /// </summary>
    Task EnsureSegmentWillBeGeneratedAsync(
        Guid jobId,
        int requestedSegmentIndex,
        List<HlsSegment> allSegments,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Detaches a stream session from a job. If no sessions remain, the job may be cleaned up.
    /// </summary>
    void DetachSession(Guid jobId, Guid streamSessionId);

    /// <summary>
    /// Playback closed: detach the session from every job and stop ffmpeg on jobs left
    /// without sessions. Ready segments stay cached; the next session restarts on demand.
    /// </summary>
    Task ReleaseSessionAsync(Guid streamSessionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cleans up stale jobs that have no attached sessions for more than the specified duration.
    /// Also removes leftover sidecar subtitle cache under the same indexed-file folder.
    /// </summary>
    Task CleanupStaleJobsAsync(TimeSpan staleThreshold, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the current segment index (last completed segment) for a job.
    /// </summary>
    int GetCurrentSegmentIndex(Guid jobId);

    /// <summary>
    /// Finds an active video (non-audio) transcode job for the indexed file, if any.
    /// Used to soft-gate demuxed audio until video init.m4s is ready.
    /// </summary>
    TranscodeJob? FindVideoJobForIndexedFile(Guid indexedFileId);

    /// <summary>
    /// Video ffmpeg processes currently running. The requesting job is included.
    /// Audio-only jobs are not. Used as an ABR congestion hint.
    /// </summary>
    int CountRunningVideoEncodes();

    /// <summary>
    /// Technical view of running jobs for a diagnostic archive. Paths are omitted.
    /// </summary>
    IReadOnlyList<TranscodeJobDiagnosticSnapshot> GetDiagnosticSnapshots();
}

public readonly record struct TranscodeJobDiagnosticSnapshot(
    Guid JobId,
    Guid IndexedFileId,
    string Quality,
    string? VideoCodec,
    string? AudioCodec,
    bool IsAudioOnly,
    bool IsFfmpegRunning,
    bool IsCopyRemux,
    int TargetSegmentIndex,
    int LastRequestedSegmentIndex,
    int GeneratingFromSegmentIndex,
    int GeneratingUntilSegmentIndex,
    int WindowStartIndex);

public class TranscodeJob
{
    public required Guid JobId { get; init; }
    public required Guid IndexedFileId { get; init; }
    public required string Quality { get; init; }
    public required string? VideoCodec { get; init; }
    public required string? AudioCodec { get; init; }
    public required int AudioTrackIndex { get; init; }
    /// <summary>
    /// Output channel count for an audio encode job (HlsAudioChannelPolicy). Null: source layout.
    /// </summary>
    public int? AudioChannels { get; init; }
    public required bool IsAudioOnly { get; init; }
    public int? SubtitleBurnInStreamIndex { get; init; }
    public required string OutputDirectory { get; init; }
    public required string InputFilePath { get; init; }

    /// <summary>
    /// Optional hook (Peer federated piece cache) to ensure local bytes cover a time window
    /// before ffmpeg starts a remux/encode window.
    /// </summary>
    public Func<TimeSpan, TimeSpan, CancellationToken, Task>? EnsureInputCoverageAsync { get; set; }

    /// <summary>
    /// Playlist grid passed by the caller (required when IndexedFileId is a
    /// RemoteIndexedFile id with no local HlsSegments rows).
    /// </summary>
    public List<HlsSegment>? StreamingSegments { get; set; }

    public CancellationTokenSource? FfmpegCancellation { get; set; }
    public Task? FfmpegTask { get; set; }
    public ConcurrentDictionary<Guid, byte> AttachedStreamSessions { get; } = new();
    public DateTime LastPingTime { get; set; } = DateTime.UtcNow;
    public int TargetSegmentIndex { get; set; }
    /// <summary>
    /// Highest media segment index requested by a client GET for this job.
    /// Used to stop lookahead remux after the player pauses.
    /// </summary>
    public int LastRequestedSegmentIndex { get; set; } = -1;

    /// <summary>
    /// True once this generation served init or a media .m4s. Empty cache after that is a wipe.
    /// A resume (remux head in staging, encode window not landed) has no files yet: not a wipe.
    /// </summary>
    public bool HasObservedReadyOutput { get; set; }
    /// <summary>
    /// Most recent media segment index from a client GET (not max).
    /// </summary>
    public int LastClientMediaSegmentRequest { get; set; } = -1;
    /// <summary>
    /// First deliver segment index the currently running encode ffmpeg will produce.
    /// Remux multi-head RAP starts are tracked in <see cref="RemuxRapSegmentIndices"/>.
    /// </summary>
    public int GeneratingFromSegmentIndex { get; set; } = -1;
    /// <summary>
    /// Highest segment index the currently running encode ffmpeg will produce (inclusive).
    /// </summary>
    public int GeneratingUntilSegmentIndex { get; set; } = -1;
    /// <summary>
    /// Anchor index of the current encode window (the segment a seek/initial start began at).
    /// Set on every encode (re)start and preserved across cooperative continues, so a
    /// no-purge seek that keeps far-away segments from a previous window does not fool the
    /// contiguous scan (which otherwise anchors at the lowest index on disk). Remux jobs
    /// leave this at -1 and use the disk scan.
    /// </summary>
    public int WindowStartIndex { get; set; } = -1;
    public int BufferSize { get; init; } = 10;
    /// <summary>
    /// Cooperative remux heads. Encode jobs leave this empty.
    /// </summary>
    public ConcurrentDictionary<int, TranscodeRemuxHead> RemuxHeads { get; } = new();
    /// <summary>
    /// Segment indices that opened a remux RAP window (head deliver start). Used for Exo demote-on-serve.
    /// </summary>
    public ConcurrentDictionary<int, byte> RemuxRapSegmentIndices { get; } = new();
    /// <summary>
    /// Immutable owner of each ready remux media segment (head id). Set once on promote.
    /// </summary>
    public ConcurrentDictionary<int, int> RemuxSegmentOwners { get; } = new();
    private int _nextRemuxHeadId;

    public int AllocateRemuxHeadId() => Interlocked.Increment(ref _nextRemuxHeadId);

    public bool IsFfmpegRunning =>
        FfmpegTask is { IsCompleted: false }
        || RemuxHeads.Values.Any(static h => h.IsRunning);

    public bool IsRemuxRapSegment(int segmentIndex) =>
        RemuxRapSegmentIndices.ContainsKey(segmentIndex);

    /// <summary>
    /// Video or audio bitstream copy. Remux jobs run to EOF; encode jobs stay windowed.
    /// </summary>
    public bool IsCopyRemux =>
        IsAudioOnly
            ? string.IsNullOrEmpty(AudioCodec)
              || string.Equals(AudioCodec, "copy", StringComparison.OrdinalIgnoreCase)
            : string.IsNullOrEmpty(VideoCodec)
              || string.Equals(VideoCodec, "copy", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Per-job lock to prevent concurrent FFmpeg process starts from parallel segment requests.
    /// </summary>
    public SemaphoreSlim FfmpegStartLock { get; } = new(1, 1);

    /// <summary>
    /// Highest contiguous ready media segment index in the output directory.
    /// Mid-seek windows start at N (not 0); never report N-1 when N is present but unready
    /// (that caused infinite ContinueJob regenerating the same window).
    /// </summary>
    public int GetCurrentSegmentIndex()
    {
        if (!Directory.Exists(OutputDirectory))
            return -1;

        // Encode windows anchor at WindowStartIndex: report the contiguous ready run starting
        // exactly there. Kept segments from an earlier (no-purge) seek window sit at unrelated
        // indices and must not be picked up by the lowest-index disk scan below. Encode always
        // produces in order, so leading unready placeholders cannot precede the anchor.
        if (WindowStartIndex >= 0)
        {
            var tip = WindowStartIndex - 1;
            var expectedFromAnchor = WindowStartIndex;
            while (IsReadyMediaSegment(Path.Combine(OutputDirectory, $"{expectedFromAnchor}.m4s")))
            {
                tip = expectedFromAnchor;
                expectedFromAnchor++;
            }

            return tip;
        }

        var indices = Directory.GetFiles(OutputDirectory, "*.m4s")
            .Select(static f =>
            {
                var fileName = Path.GetFileNameWithoutExtension(f);
                if (string.Equals(fileName, "init", StringComparison.OrdinalIgnoreCase))
                    return -1;

                return int.TryParse(fileName, out var segmentIndex) ? segmentIndex : -1;
            })
            .Where(static n => n >= 0)
            .Distinct()
            .OrderBy(static n => n)
            .ToList();

        if (indices.Count == 0)
            return -1;

        // Skip leading unready placeholders, then take the contiguous ready run.
        var i = 0;
        while (i < indices.Count
               && !IsReadyMediaSegment(Path.Combine(OutputDirectory, $"{indices[i]}.m4s")))
        {
            i++;
        }

        if (i >= indices.Count)
            return -1;

        var current = indices[i];
        var expected = current + 1;
        for (var j = i + 1; j < indices.Count; j++)
        {
            if (indices[j] != expected)
                break;

            if (!IsReadyMediaSegment(Path.Combine(OutputDirectory, $"{indices[j]}.m4s")))
                break;

            current = indices[j];
            expected++;
        }

        return current;
    }

    private static bool IsReadyMediaSegment(string path)
    {
        try
        {
            var length = new FileInfo(path).Length;
            // Full fMP4 validation lives in Application; here only reject empty/tiny placeholders
            // so Domain stays dependency-free.
            return length >= 32;
        }
        catch (IOException)
        {
            return false;
        }
    }
}

/// <summary>
/// One cooperative remux ffmpeg window. Writes to staging then promotes
/// immutable shared <c>N.m4s</c> files.
/// </summary>
public sealed class TranscodeRemuxHead
{
    public required int Id { get; init; }
    public required int From { get; init; }
    public required int UntilInclusive { get; set; }
    public required string StagingDirectory { get; init; }
    public required CancellationTokenSource Cancellation { get; init; }
    public Task? Task { get; set; }
    public int TipIndex { get; set; }

    public bool IsRunning => Task is { IsCompleted: false };
}
