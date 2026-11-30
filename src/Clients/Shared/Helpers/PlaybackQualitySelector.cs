using K7.Clients.Shared.Models;
using K7.Shared.Dtos;
using K7.Shared.Enums;

namespace K7.Clients.Shared.Helpers;

/// <summary>
/// Picks the quality a play starts on. A choice made in the player is not written back here.
/// </summary>
public static class PlaybackQualitySelector
{
    public static PlaybackQualityPreference Effective(
        VideoPlayerSettingsDto? settings,
        bool isCellular,
        bool canTranscode)
    {
        var stored = settings is null
            ? PlaybackQualityPreference.Original
            : isCellular ? settings.CellularQuality : settings.NetworkQuality;

        if (!Enum.IsDefined(stored))
            return PlaybackQualityPreference.Original;

        if (stored == PlaybackQualityPreference.Original)
            return stored;

        // Auto and a fixed rung both need an encode to leave the copy.
        if (!canTranscode)
            return PlaybackQualityPreference.Original;

        return stored;
    }

    /// <summary>
    /// Android lists every connected radio. Wi-Fi or Ethernet is the link in use
    /// when it is up, even if the cellular radio is connected too.
    /// </summary>
    public static bool UsesCellularQuality(bool cellularReported, bool wifiReported, bool ethernetReported) =>
        cellularReported && !wifiReported && !ethernetReported;

    public static VideoQualityOption? Select(
        IReadOnlyList<VideoQualityOption> options,
        PlaybackQualityPreference preference)
    {
        if (options.Count == 0)
            return null;

        var original = options.FirstOrDefault(option => option.IsOriginal);

        if (preference == PlaybackQualityPreference.Auto)
            return options.FirstOrDefault(option => option.IsAuto) ?? original ?? options[0];

        if (preference == PlaybackQualityPreference.Original || !Enum.IsDefined(preference))
            return original ?? options[0];

        var height = (int)preference;
        if (original is not null && original.Height < height)
            return original;

        var name = $"{height}p";
        return options.FirstOrDefault(option => !option.IsAuto && !option.IsOriginal && option.Label == name)
            ?? original
            ?? options[0];
    }
}
