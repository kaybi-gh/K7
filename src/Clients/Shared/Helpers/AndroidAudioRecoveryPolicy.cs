namespace K7.Clients.Shared.Helpers;

/// <summary>
/// When and how often the Android music player retries after losing the network (tunnel, dead
/// zone, Wi-Fi to cellular). Error codes are the Media3 <c>PlaybackException</c> ones.
/// </summary>
public static class AndroidAudioRecoveryPolicy
{
    public const int IoUnspecified = 2000;
    public const int IoNetworkConnectionFailed = 2001;
    public const int IoNetworkConnectionTimeout = 2002;

    /// <summary>
    /// Loader retries before Media3 reports an error (its default is 3). The buffer keeps
    /// playing meanwhile.
    /// </summary>
    public const int MinLoadRetryCount = 6;

    /// <summary>Past this, resuming by surprise is worse than staying stopped.</summary>
    public static readonly TimeSpan GiveUpAfter = TimeSpan.FromMinutes(10);

    private static readonly TimeSpan MaxDelay = TimeSpan.FromSeconds(30);

    public static bool IsTransient(int errorCode, int? httpStatus)
    {
        if (httpStatus is { } status)
            return status is 408 or 429 or >= 500;

        return errorCode is IoUnspecified or IoNetworkConnectionFailed or IoNetworkConnectionTimeout;
    }

    /// <summary>
    /// A rejected token does not heal by itself: fail at once so the session refresh can run.
    /// </summary>
    public static bool ShouldRetryLoad(int? httpStatus) => httpStatus is not (401 or 403);

    /// <summary>Delay before the retry (2, 4, 8, 16, then 30 s), or null to give up.</summary>
    public static TimeSpan? NextDelay(int attempt, TimeSpan elapsed)
    {
        if (elapsed >= GiveUpAfter)
            return null;

        var exponent = Math.Clamp(attempt, 1, 5);
        var delay = TimeSpan.FromSeconds(1 << exponent);
        return delay < MaxDelay ? delay : MaxDelay;
    }
}
