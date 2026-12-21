using K7.Shared.Constants;
using K7.Shared.Dtos;
using K7.Shared.Helpers;
using K7.Shared.Interfaces;

namespace K7.Shared.Extensions;

/// <summary>
/// Saves of the settings an account inherits from the server. Each one sends only what changed
/// since <c>saved</c>, or the complete set to a server that does not know partial saves.
/// </summary>
public static class UserPreferencesServiceExtensions
{
    public static Task SaveVideoPlayerSettingsAsync(
        this IUserPreferencesService service,
        VideoPlayerSettingsDto saved,
        VideoPlayerSettingsDto current,
        CancellationToken cancellationToken = default) =>
        SaveAsync(
            service,
            InheritedSettingsSectionNames.VideoPlayer,
            SettingsPatchBuilder.Create(saved, current),
            null,
            () => service.UpdateUserVideoPlayerSettingsAsync(current, cancellationToken),
            cancellationToken);

    public static Task SaveAudioPlayerSettingsAsync(
        this IUserPreferencesService service,
        AudioPlayerSettingsDto saved,
        AudioPlayerSettingsDto current,
        CancellationToken cancellationToken = default) =>
        SaveAsync(
            service,
            InheritedSettingsSectionNames.AudioPlayer,
            SettingsPatchBuilder.Create(saved, current),
            null,
            () => service.UpdateUserAudioPlayerSettingsAsync(current, cancellationToken),
            cancellationToken);

    public static Task SaveVideoPlaybackPolicyAsync(
        this IUserPreferencesService service,
        VideoPlaybackPolicySettingsDto saved,
        VideoPlaybackPolicySettingsDto current,
        CancellationToken cancellationToken = default) =>
        SaveAsync(
            service,
            InheritedSettingsSectionNames.VideoPlaybackPolicy,
            SettingsPatchBuilder.Create(saved, current),
            null,
            () => service.UpdateUserVideoPlaybackPolicySettingsAsync(current, cancellationToken),
            cancellationToken);

    public static Task SaveAudioPlaybackPolicyAsync(
        this IUserPreferencesService service,
        AudioPlaybackPolicySettingsDto saved,
        AudioPlaybackPolicySettingsDto current,
        CancellationToken cancellationToken = default) =>
        SaveAsync(
            service,
            InheritedSettingsSectionNames.AudioPlaybackPolicy,
            SettingsPatchBuilder.Create(saved, current),
            null,
            () => service.UpdateUserAudioPlaybackPolicySettingsAsync(current, cancellationToken),
            cancellationToken);

    public static Task SaveTrackSelectionPreferencesAsync(
        this IUserPreferencesService service,
        TrackSelectionPreferencesDto saved,
        TrackSelectionPreferencesDto current,
        Guid? libraryId = null,
        CancellationToken cancellationToken = default) =>
        SaveAsync(
            service,
            InheritedSettingsSectionNames.TrackSelection,
            SettingsPatchBuilder.Create(saved, current),
            libraryId,
            () => service.UpdateUserTrackSelectionPreferencesAsync(current, libraryId, cancellationToken),
            cancellationToken);

    private static async Task SaveAsync(
        IUserPreferencesService service,
        string section,
        SettingsPatchDto patch,
        Guid? libraryId,
        Func<Task> saveComplete,
        CancellationToken cancellationToken)
    {
        if (patch.IsEmpty)
            return;

        if (!await service.PatchUserSettingsAsync(section, patch, libraryId, cancellationToken))
            await saveComplete();
    }
}
