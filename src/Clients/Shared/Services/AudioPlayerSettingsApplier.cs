using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Shared;
using K7.Shared.Dtos;

namespace K7.Clients.Shared.Services;

/// <summary>
/// Hands the music settings of the account to the player of this device, which keeps the last
/// ones it got for offline starts. What the device chose for its own sound comes first. Runs at sign-in and after each change on the settings page.
/// </summary>
public sealed class AudioPlayerSettingsApplier(
    IAudioPlayerService audioPlayer,
    AutoplayService autoplay,
    IDeviceStorageService deviceStorage)
{
    public void Apply(AudioPlayerSettingsDto accountSettings)
    {
        var settings = DeviceSoundSettings.Read(deviceStorage).Over(accountSettings);

        audioPlayer.SetLoudnessEnabled(settings.LoudnessEnabled);
        audioPlayer.SetLoudnessTargetLufs(settings.LoudnessTargetLufs);
        audioPlayer.SetLoudnessPreampDb(settings.LoudnessPreampDb);
        audioPlayer.SetLimiterEnabled(settings.LimiterEnabled);
        audioPlayer.SetEqEnabled(settings.EqEnabled);
        audioPlayer.SetEqBands(settings.EqBands);
        audioPlayer.SetEqPresetName(settings.EqPresetName);
        audioPlayer.SetCrossfadeDuration(settings.CrossfadeDuration);

        if (settings.AdaptiveCrossfade != audioPlayer.AdaptiveCrossfade)
            audioPlayer.ToggleAdaptiveCrossfade();

        autoplay.SetEnabled(settings.AutoplayEnabled);

        deviceStorage.Set(PreferenceKeys.STREAMING_QUALITY_WIFI, settings.StreamingQualityWifi);
        deviceStorage.Set(PreferenceKeys.STREAMING_QUALITY_MOBILE, settings.StreamingQualityMobile);

        audioPlayer.SetShowFullscreenOnPlay(settings.ShowFullscreenOnPlay);
        audioPlayer.SetKeepScreenOn(settings.KeepScreenOn);
        audioPlayer.SetSkipBackSeconds(settings.SkipBackSeconds);
        audioPlayer.SetSkipForwardSeconds(settings.SkipForwardSeconds);
    }
}
