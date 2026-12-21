using K7.Server.Application.Common.Settings;
using K7.Shared.Dtos;

namespace K7.Server.Application.Common.Services;

public interface IPlaybackPolicySettingsProvider
{
    Task<VideoPlaybackPolicySettingsDto> GetEffectiveVideoPolicyAsync(
        Guid? userId,
        CancellationToken cancellationToken = default);

    Task<AudioPlaybackPolicySettingsDto> GetEffectiveAudioPolicyAsync(
        Guid? userId,
        CancellationToken cancellationToken = default);

    Task<VideoPlaybackPolicySettingsDto> GetEffectiveVideoPolicyAsync(
        Guid? userId,
        Guid? sharedProfileId,
        CancellationToken cancellationToken = default);

    Task<AudioPlaybackPolicySettingsDto> GetEffectiveAudioPolicyAsync(
        Guid? userId,
        Guid? sharedProfileId,
        CancellationToken cancellationToken = default);
}

public class PlaybackPolicySettingsProvider(IInheritedSettingsService inheritedSettings) : IPlaybackPolicySettingsProvider
{
    public Task<VideoPlaybackPolicySettingsDto> GetEffectiveVideoPolicyAsync(
        Guid? userId,
        CancellationToken cancellationToken = default) =>
        GetEffectiveVideoPolicyAsync(userId, sharedProfileId: null, cancellationToken);

    public Task<AudioPlaybackPolicySettingsDto> GetEffectiveAudioPolicyAsync(
        Guid? userId,
        CancellationToken cancellationToken = default) =>
        GetEffectiveAudioPolicyAsync(userId, sharedProfileId: null, cancellationToken);

    public Task<VideoPlaybackPolicySettingsDto> GetEffectiveVideoPolicyAsync(
        Guid? userId,
        Guid? sharedProfileId,
        CancellationToken cancellationToken = default) =>
        inheritedSettings.GetEffectiveAsync(
            InheritedSettingsSections.VideoPlaybackPolicy, new SettingsScope(userId, sharedProfileId), cancellationToken);

    public Task<AudioPlaybackPolicySettingsDto> GetEffectiveAudioPolicyAsync(
        Guid? userId,
        Guid? sharedProfileId,
        CancellationToken cancellationToken = default) =>
        inheritedSettings.GetEffectiveAsync(
            InheritedSettingsSections.AudioPlaybackPolicy, new SettingsScope(userId, sharedProfileId), cancellationToken);
}
