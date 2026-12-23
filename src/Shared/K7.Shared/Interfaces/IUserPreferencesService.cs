using K7.Shared.Dtos;
using K7.Shared.Dtos.CustomNav;
using K7.Shared.Dtos.Home;
using K7.Shared.Dtos.Requests;
using K7.Shared.Enums;
using K7.Shared.Theming;

namespace K7.Shared.Interfaces;

public interface IUserPreferencesService
{
    Task<IReadOnlyList<Guid>> GetSelfLibraryExclusionsAsync(CancellationToken cancellationToken = default);
    Task UpdateSelfLibraryExclusionsAsync(UpdateSelfLibraryExclusionsRequest request, CancellationToken cancellationToken = default);
    Task<HomeLayoutDto> GetHomeLayoutAsync(CancellationToken cancellationToken = default);
    Task UpdateHomeLayoutAsync(HomeLayoutDto layout, CancellationToken cancellationToken = default);
    Task ResetHomeLayoutAsync(CancellationToken cancellationToken = default);
    Task<CustomNavLayoutDto> GetCustomNavLayoutAsync(CancellationToken cancellationToken = default);
    Task UpdateCustomNavLayoutAsync(CustomNavLayoutDto layout, CancellationToken cancellationToken = default);
    Task ResetCustomNavLayoutAsync(CancellationToken cancellationToken = default);
    Task<CardPageLayoutDto> GetCardPageLayoutAsync(CardPage page, CancellationToken cancellationToken = default);
    Task UpdateCardPageLayoutAsync(CardPage page, CardPageLayoutDto layout, CancellationToken cancellationToken = default);
    Task ResetCardPageLayoutAsync(CardPage page, CancellationToken cancellationToken = default);
    Task<Guid> UploadCustomNavCoverAsync(
        Guid itemId,
        Stream? stream = null,
        string? fileName = null,
        Guid? sourcePictureId = null,
        Guid? replacePictureId = null,
        CancellationToken cancellationToken = default);
    Task<GeneralPreferencesDto> GetEffectiveGeneralPreferencesAsync(CancellationToken cancellationToken = default);
    Task UpdateUserGeneralPreferencesAsync(GeneralPreferencesDto settings, CancellationToken cancellationToken = default);
    Task ResetUserGeneralPreferencesAsync(CancellationToken cancellationToken = default);
    Task<AppearancePreferencesDto> GetAppearancePreferencesAsync(CancellationToken cancellationToken = default);
    Task UpdateAppearancePreferencesAsync(AppearancePreferencesDto preferences, CancellationToken cancellationToken = default);
    Task ResetAppearancePreferencesAsync(CancellationToken cancellationToken = default);
    Task<VideoPlayerSettingsDto> GetEffectiveVideoPlayerSettingsAsync(CancellationToken cancellationToken = default);
    Task UpdateUserVideoPlayerSettingsAsync(VideoPlayerSettingsDto settings, CancellationToken cancellationToken = default);
    Task ResetUserVideoPlayerSettingsAsync(CancellationToken cancellationToken = default);
    Task<AudioPlayerSettingsDto> GetEffectiveAudioPlayerSettingsAsync(CancellationToken cancellationToken = default);
    Task UpdateUserAudioPlayerSettingsAsync(AudioPlayerSettingsDto settings, CancellationToken cancellationToken = default);
    Task ResetUserAudioPlayerSettingsAsync(CancellationToken cancellationToken = default);
    Task<TrackSelectionPreferencesDto> GetEffectiveTrackSelectionPreferencesAsync(Guid? libraryId = null, CancellationToken cancellationToken = default);
    Task UpdateUserTrackSelectionPreferencesAsync(TrackSelectionPreferencesDto preferences, Guid? libraryId = null, CancellationToken cancellationToken = default);
    Task ResetUserTrackSelectionPreferencesAsync(Guid? libraryId = null, CancellationToken cancellationToken = default);
    Task UpsertLastVideoTrackSelectionAsync(Guid mediaId, LastVideoTrackSelectionDto selection, CancellationToken cancellationToken = default);
    Task<VideoPlaybackPolicySettingsDto> GetEffectiveVideoPlaybackPolicySettingsAsync(CancellationToken cancellationToken = default);
    Task UpdateUserVideoPlaybackPolicySettingsAsync(VideoPlaybackPolicySettingsDto settings, CancellationToken cancellationToken = default);
    Task ResetUserVideoPlaybackPolicySettingsAsync(CancellationToken cancellationToken = default);
    Task<AudioPlaybackPolicySettingsDto> GetEffectiveAudioPlaybackPolicySettingsAsync(CancellationToken cancellationToken = default);
    Task UpdateUserAudioPlaybackPolicySettingsAsync(AudioPlaybackPolicySettingsDto settings, CancellationToken cancellationToken = default);
    Task ResetUserAudioPlaybackPolicySettingsAsync(CancellationToken cancellationToken = default);
    Task<SyncPlayPreferencesDto> GetSyncPlayPreferencesAsync(CancellationToken cancellationToken = default);
    Task UpdateSyncPlayPreferencesAsync(SyncPlayPreferencesDto preferences, CancellationToken cancellationToken = default);
    Task<SharedProfilePreferencesDto> GetSharedProfilePreferencesAsync(CancellationToken cancellationToken = default);
    Task UpdateSharedProfilePreferencesAsync(SharedProfilePreferencesDto preferences, CancellationToken cancellationToken = default);
    /// <summary>
    /// Saves the settings the account just changed and leaves the others as they are.
    /// <paramref name="section"/> is one of <see cref="K7.Shared.Constants.InheritedSettingsSectionNames"/>.
    /// Returns false when the server does not know partial saves: nothing is saved then.
    /// </summary>
    Task<bool> PatchUserSettingsAsync(string section, SettingsPatchDto patch, Guid? libraryId = null, CancellationToken cancellationToken = default);
    /// <summary>The playback settings the account chose for itself, or null when the server cannot tell.</summary>
    Task<List<SettingOverrideDto>?> GetSettingOverridesAsync(CancellationToken cancellationToken = default);
    Task<bool> UserSettingExistsAsync(string key, CancellationToken cancellationToken = default);
}
