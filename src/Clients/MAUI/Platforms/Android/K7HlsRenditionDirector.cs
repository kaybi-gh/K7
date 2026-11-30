using AndroidX.Media3.Common;
using AndroidX.Media3.ExoPlayer.Source;
using AndroidX.Media3.ExoPlayer.Source.Chunk;
using AndroidX.Media3.ExoPlayer.TrackSelection;
using AndroidX.Media3.ExoPlayer.Upstream;
using K7.Clients.MAUI.Controls.Video;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Models;

namespace K7.Clients.MAUI.Platforms.Android;

/// <summary>
/// Picks the HLS video rung inside the adaptive selection ExoPlayer already owns.
/// <see cref="ExoTrackSelectionDefinition.Type"/> is <c>TYPE_UNSET</c>, not the video
/// track type, so the video group is detected from the sample mime. The index applies
/// on the next segment. A track override is only used when that rung sits in another group.
/// </summary>
internal static class K7HlsRenditionDirector
{
    internal static readonly K7HlsTrackSelectionFactory Factory = new();

    private static VideoQualityOption? _quality;
    private static bool _videoSelectionWrapped;

    internal static bool VideoSelectionWrapped => Volatile.Read(ref _videoSelectionWrapped);

    internal static void NoteVideoSelectionWrapped(bool wrapped) =>
        Volatile.Write(ref _videoSelectionWrapped, wrapped);

    internal static void Use(VideoQualityOption? quality) => Volatile.Write(ref _quality, quality);

    internal static int Resolve(BaseTrackSelection selection)
    {
        var quality = Volatile.Read(ref _quality);
        var count = selection.Length();
        if (count <= 0)
            return -1;

        var choices = new HlsVideoTrackChoice[count];
        for (var i = 0; i < count; i++)
        {
            var format = selection.GetFormat(i);
            choices[i] = new HlsVideoTrackChoice(format?.Height ?? 0, format?.Bitrate ?? 0);
        }

        var pick = HlsRenditionPicker.PickIndex(choices, quality);
        return pick >= 0 && pick < count ? pick : -1;
    }
}

internal sealed class K7HlsTrackSelectionFactory : Java.Lang.Object, IExoTrackSelectionFactory
{
    private readonly AdaptiveTrackSelection.Factory _adaptive = new();

    public IExoTrackSelection[]? CreateTrackSelections(
        ExoTrackSelectionDefinition[]? definitions,
        IBandwidthMeter? bandwidthMeter,
        MediaSourceMediaPeriodId? mediaPeriodId,
        Timeline? timeline)
    {
        var created = _adaptive.CreateTrackSelections(definitions, bandwidthMeter, mediaPeriodId, timeline);
        if (created is null || definitions is null)
            return created;

        var wrapped = false;
        var count = Math.Min(created.Length, definitions.Length);
        for (var i = 0; i < count; i++)
        {
            var definition = definitions[i];
            if (definition is null || created[i] is null || definition.Group is null)
                continue;
            if (definition.Tracks is not { Count: >= 2 } listed)
                continue;
            if (!IsVideoGroup(definition.Group, listed[0]))
                continue;

            var tracks = new int[listed.Count];
            for (var track = 0; track < tracks.Length; track++)
                tracks[track] = listed[track];

            if (created[i] is AdaptiveTrackSelection adaptive)
                K7DeferredHlsTrackSelection.Share(adaptive);
            else if (bandwidthMeter is not null)
                K7DeferredHlsTrackSelection.Share(new AdaptiveTrackSelection(definition.Group, tracks, bandwidthMeter));
            else
                continue;

            created[i] = new K7DeferredHlsTrackSelection(definition.Group, tracks);
            wrapped = true;
            NativeVideoDebug.Log("HlsRendition wrap count=" + tracks.Length);
        }

        K7HlsRenditionDirector.NoteVideoSelectionWrapped(wrapped);
        return created;
    }

    private static bool IsVideoGroup(TrackGroup group, int trackIndex)
    {
        try
        {
            var format = group.GetFormat(trackIndex);
            var mime = format?.SampleMimeType;
            if (!string.IsNullOrEmpty(mime))
                return mime.StartsWith("video/", StringComparison.OrdinalIgnoreCase);

            return (format?.Height ?? 0) > 0;
        }
        catch
        {
            return false;
        }
    }
}

/// <summary>
/// Adaptive selection for Auto. A fixed rung only changes the index used for the next chunk
/// and drops prefetched segments of the previous rung past the one currently playing.
/// The Java peer Exo calls may not be the instance constructed here, so the adaptive
/// delegate and the chosen index live on statics.
/// </summary>
internal sealed class K7DeferredHlsTrackSelection : BaseTrackSelection
{
    private static AdaptiveTrackSelection? _sharedAdaptive;
    private static int _loggedPick = int.MinValue;

    private readonly AdaptiveTrackSelection? _adaptive;

    internal static void Share(AdaptiveTrackSelection adaptive) =>
        Volatile.Write(ref _sharedAdaptive, adaptive);

    public K7DeferredHlsTrackSelection(TrackGroup group, int[] tracks)
        : base(group, tracks)
    {
        _adaptive = Volatile.Read(ref _sharedAdaptive);
    }

    public K7DeferredHlsTrackSelection(IntPtr handle, global::Android.Runtime.JniHandleOwnership transfer)
        : base(handle, transfer)
    {
        _adaptive = Volatile.Read(ref _sharedAdaptive);
    }

    public override int SelectedIndex
    {
        get
        {
            if (TryPick(out var pick))
                return pick;

            return AdaptiveIndex();
        }
    }

    public override int SelectionReason
    {
        get
        {
            if (TryPick(out _))
                return C.SelectionReasonManual;

            var adaptive = Adaptive();
            if (adaptive is null)
                return C.SelectionReasonUnknown;

            try
            {
                return adaptive.SelectionReason;
            }
            catch
            {
                return C.SelectionReasonUnknown;
            }
        }
    }

    public override Java.Lang.Object? SelectionData
    {
        get
        {
            if (TryPick(out _))
                return null;

            try
            {
                return Adaptive()?.SelectionData;
            }
            catch
            {
                return null;
            }
        }
    }

    public override void UpdateSelectedTrack(
        long playbackPositionUs,
        long bufferedDurationUs,
        long availableDurationUs,
        IList<MediaChunk>? queue,
        IMediaChunkIterator[]? mediaChunkIterators)
    {
        if (TryPick(out _))
            return;

        var adaptive = Adaptive();
        if (adaptive is null)
            return;

        try
        {
            adaptive.UpdateSelectedTrack(
                playbackPositionUs,
                bufferedDurationUs,
                availableDurationUs,
                queue!,
                mediaChunkIterators!);
        }
        catch
        {
        }
    }

    public override int EvaluateQueueSize(long playbackPositionUs, IList<MediaChunk>? queue)
    {
        if (queue is null || queue.Count == 0)
            return 0;

        if (!TryPick(out var pick))
        {
            var adaptive = Adaptive();
            if (adaptive is null)
                return queue.Count;

            try
            {
                return adaptive.EvaluateQueueSize(playbackPositionUs, queue);
            }
            catch
            {
                return queue.Count;
            }
        }

        Format? target = null;
        try
        {
            target = GetFormat(pick);
        }
        catch
        {
            return queue.Count;
        }

        var keep = 0;
        foreach (var chunk in queue)
        {
            if (chunk is null)
                break;

            var sameRung = target is not null
                && chunk.TrackFormat is not null
                && chunk.TrackFormat.Height == target.Height
                && chunk.TrackFormat.Bitrate == target.Bitrate;
            if (sameRung || chunk.StartTimeUs <= playbackPositionUs)
            {
                keep++;
                continue;
            }

            break;
        }

        return keep;
    }

    private AdaptiveTrackSelection? Adaptive() => _adaptive ?? Volatile.Read(ref _sharedAdaptive);

    private int AdaptiveIndex()
    {
        var adaptive = Adaptive();
        if (adaptive is null)
            return 0;

        try
        {
            return adaptive.SelectedIndex;
        }
        catch
        {
            return 0;
        }
    }

    private bool TryPick(out int pick)
    {
        pick = -1;
        try
        {
            pick = K7HlsRenditionDirector.Resolve(this);
        }
        catch
        {
            return false;
        }

        if (pick < 0)
            return false;

        if (pick != _loggedPick)
        {
            _loggedPick = pick;
            NativeVideoDebug.Log("HlsRendition nextIndex=" + pick);
        }

        return true;
    }
}
