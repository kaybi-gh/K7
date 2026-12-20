using AndroidX.Media3.Common;
using AndroidX.Media3.DataSource;
using AndroidX.Media3.ExoPlayer;
using AndroidX.Media3.ExoPlayer.Upstream;
using K7.Clients.Shared.Helpers;

namespace K7.Clients.MAUI.Platforms.Android.Services;

/// <summary>
/// Buffer, load retries and error details of the music players, tuned for a phone that loses the
/// network on the road.
/// </summary>
internal static class AndroidAudioStreaming
{
    private const int BufferMs = 120_000;

    // The Media3 default for audio (about 13 MB) holds less than two minutes of FLAC.
    private const int BufferBytes = 24 * 1024 * 1024;

    public static DefaultLoadControl CreateLoadControl() =>
        new DefaultLoadControl.Builder()!
            .SetBufferDurationsMs(
                BufferMs,
                BufferMs,
                DefaultLoadControl.DefaultBufferForPlaybackMs,
                DefaultLoadControl.DefaultBufferForPlaybackAfterRebufferMs)!
            .SetTargetBufferBytes(BufferBytes)!
            .Build()!;

    public static int? GetHttpStatus(Java.Lang.Throwable? error)
    {
        for (var depth = 0; depth < 8 && error is not null; depth++)
        {
            if (error is HttpDataSourceInvalidResponseCodeException invalid)
                return invalid.ResponseCode;

            error = error.Cause;
        }

        return null;
    }

    /// <summary>Exception chain for the diagnostic log.</summary>
    public static string DescribeCauses(Java.Lang.Throwable? error)
    {
        var parts = new List<string>();
        for (var depth = 0; depth < 8 && error is not null; depth++)
        {
            parts.Add($"{error.Class?.SimpleName}: {error.Message}");
            error = error.Cause;
        }

        return string.Join(" <- ", parts);
    }

    internal sealed class LoadErrorPolicy : DefaultLoadErrorHandlingPolicy
    {
        public override int GetMinimumLoadableRetryCount(int dataType) =>
            Math.Max(AndroidAudioRecoveryPolicy.MinLoadRetryCount, base.GetMinimumLoadableRetryCount(dataType));

        public override long GetRetryDelayMsFor(LoadErrorHandlingPolicyLoadErrorInfo? loadErrorInfo) =>
            AndroidAudioRecoveryPolicy.ShouldRetryLoad(GetHttpStatus(loadErrorInfo?.Exception))
                ? base.GetRetryDelayMsFor(loadErrorInfo)
                : C.TimeUnset;
    }
}
