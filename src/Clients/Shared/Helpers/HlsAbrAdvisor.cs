namespace K7.Clients.Shared.Helpers;

public enum HlsAbrStep
{
    Hold,
    Down,
    Up
}

/// <summary>
/// One ABR sample. Index 0 is the lowest rung. Throughput is the client path
/// only (bytes over transfer time minus server wait), so a busy transcoder
/// does not look like a slow link.
/// </summary>
public readonly record struct HlsAbrObservation(
    int CurrentIndex,
    int VariantCount,
    int CurrentMaxBitrate,
    int HigherMaxBitrate,
    double BufferAheadSeconds,
    double ClientThroughputBitsPerSecond,
    int SegmentWaitMs,
    int SegmentStatusCode,
    int ActiveTranscodes,
    double SecondsSinceSwitch,
    bool Locked);

/// <summary>
/// Picks at most one ladder step. Server wait, 5xx, or other running encodes
/// hold the rung. A critical buffer may step down once. A weak client link is
/// what keeps walking down. Manual quality sets <see cref="HlsAbrObservation.Locked"/>.
/// </summary>
public static class HlsAbrAdvisor
{
    public const int ServerWaitCongestedMs = 1500;

    public const int CompetingEncodes = 2;

    public const double MinSwitchIntervalSeconds = 8;

    public const double CriticalBufferSeconds = 4;

    public const double LowBufferSeconds = 10;

    public const double ComfortableBufferSeconds = 16;

    public static HlsAbrStep Decide(HlsAbrObservation observation)
    {
        if (observation.Locked || observation.VariantCount <= 1 || observation.CurrentIndex < 0)
            return HlsAbrStep.Hold;

        var serverBusy = observation.SegmentStatusCode >= 500
            || observation.SegmentWaitMs >= ServerWaitCongestedMs
            || (observation.ActiveTranscodes >= CompetingEncodes
                && observation.ClientThroughputBitsPerSecond >= observation.CurrentMaxBitrate * 0.85);

        if (serverBusy)
        {
            if (observation.SecondsSinceSwitch < MinSwitchIntervalSeconds)
                return HlsAbrStep.Hold;

            if (observation.BufferAheadSeconds < CriticalBufferSeconds && observation.CurrentIndex > 0)
                return HlsAbrStep.Down;

            return HlsAbrStep.Hold;
        }

        if (observation.SecondsSinceSwitch < MinSwitchIntervalSeconds)
            return HlsAbrStep.Hold;

        var headroom = observation.ClientThroughputBitsPerSecond * 0.75;
        if (observation.BufferAheadSeconds < LowBufferSeconds
            && observation.CurrentIndex > 0
            && headroom < observation.CurrentMaxBitrate)
        {
            return HlsAbrStep.Down;
        }

        if (observation.BufferAheadSeconds >= ComfortableBufferSeconds
            && observation.HigherMaxBitrate > 0
            && observation.CurrentIndex < observation.VariantCount - 1
            && headroom > observation.HigherMaxBitrate * 1.1)
        {
            return HlsAbrStep.Up;
        }

        return HlsAbrStep.Hold;
    }

    /// <summary>
    /// Index to show next, or -1 to keep the current rung. A tight client buffer
    /// jumps to the highest rung the measured throughput can carry, without waiting
    /// out the cooldown. Server wait still holds, or steps down once.
    /// </summary>
    public static int SelectIndex(IReadOnlyList<int> bitratesAscending, HlsAbrObservation observation)
    {
        if (observation.Locked
            || bitratesAscending is null
            || bitratesAscending.Count <= 1
            || observation.CurrentIndex < 0)
        {
            return -1;
        }

        var current = Math.Clamp(observation.CurrentIndex, 0, bitratesAscending.Count - 1);
        var currentBitrate = bitratesAscending[current];
        var serverBusy = observation.SegmentStatusCode >= 500
            || observation.SegmentWaitMs >= ServerWaitCongestedMs
            || (observation.ActiveTranscodes >= CompetingEncodes
                && observation.ClientThroughputBitsPerSecond >= currentBitrate * 0.85);

        if (serverBusy)
        {
            if (observation.SecondsSinceSwitch < MinSwitchIntervalSeconds)
                return -1;

            if (observation.BufferAheadSeconds < CriticalBufferSeconds && current > 0)
                return current - 1;

            return -1;
        }

        var headroom = observation.ClientThroughputBitsPerSecond * 0.75;
        var clientTooSlow = observation.ClientThroughputBitsPerSecond > 0
            && current > 0
            && headroom < currentBitrate;
        var bufferTight = observation.BufferAheadSeconds < 12;

        if (clientTooSlow && (bufferTight || observation.SecondsSinceSwitch >= MinSwitchIntervalSeconds))
        {
            for (var i = current - 1; i >= 0; i--)
            {
                if (bitratesAscending[i] <= headroom || i == 0)
                    return i;
            }
        }

        if (observation.SecondsSinceSwitch < MinSwitchIntervalSeconds)
            return -1;

        if (observation.BufferAheadSeconds >= ComfortableBufferSeconds
            && current < bitratesAscending.Count - 1
            && headroom > bitratesAscending[current + 1] * 1.1)
        {
            return current + 1;
        }

        return -1;
    }
}
