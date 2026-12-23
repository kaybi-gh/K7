using K7.Shared.Dtos;
using K7.Shared.Dtos.CustomNav;
using K7.Shared.Dtos.Home;
using K7.Shared.Enums;

namespace K7.Shared.Interfaces;

public interface IServerPreferencesService
{
    Task<HomeLayoutDto?> GetServerHomeLayoutAsync(CancellationToken cancellationToken = default);
    Task<HomeLayoutDto> GetEffectiveServerHomeLayoutAsync(CancellationToken cancellationToken = default);
    Task UpdateServerHomeLayoutAsync(HomeLayoutDto layout, CancellationToken cancellationToken = default);
    Task DeleteServerHomeLayoutAsync(CancellationToken cancellationToken = default);
    Task<CustomNavLayoutDto?> GetServerCustomNavLayoutAsync(CancellationToken cancellationToken = default);
    Task<CustomNavLayoutDto> GetEffectiveServerCustomNavLayoutAsync(CancellationToken cancellationToken = default);
    Task UpdateServerCustomNavLayoutAsync(CustomNavLayoutDto layout, CancellationToken cancellationToken = default);
    Task DeleteServerCustomNavLayoutAsync(CancellationToken cancellationToken = default);

    /// <summary>Null while the server has no arrangement of its own.</summary>
    Task<CardPageLayoutDto?> GetServerCardPageLayoutAsync(CardPage page, CancellationToken cancellationToken = default);
    Task UpdateServerCardPageLayoutAsync(CardPage page, CardPageLayoutDto layout, CancellationToken cancellationToken = default);
    Task DeleteServerCardPageLayoutAsync(CardPage page, CancellationToken cancellationToken = default);
    Task<ServerFeatureFlagsDto> GetServerFeatureFlagsAsync(CancellationToken cancellationToken = default);
    Task UpdateServerFeatureFlagsAsync(ServerFeatureFlagsDto flags, CancellationToken cancellationToken = default);
    Task<MusicIntelligenceStatusDto> GetMusicIntelligenceStatusAsync(CancellationToken cancellationToken = default);
    Task<VideoPlayerSettingsDto?> GetServerVideoPlayerSettingsAsync(CancellationToken cancellationToken = default);
    Task UpdateServerVideoPlayerSettingsAsync(VideoPlayerSettingsDto settings, CancellationToken cancellationToken = default);
    Task DeleteServerVideoPlayerSettingsAsync(CancellationToken cancellationToken = default);
    Task<AudioPlayerSettingsDto?> GetServerAudioPlayerSettingsAsync(CancellationToken cancellationToken = default);
    Task UpdateServerAudioPlayerSettingsAsync(AudioPlayerSettingsDto settings, CancellationToken cancellationToken = default);
    Task DeleteServerAudioPlayerSettingsAsync(CancellationToken cancellationToken = default);
    Task<TrackSelectionPreferencesDto?> GetServerTrackSelectionPreferencesAsync(Guid? libraryId = null, CancellationToken cancellationToken = default);
    Task UpdateServerTrackSelectionPreferencesAsync(TrackSelectionPreferencesDto preferences, Guid? libraryId = null, CancellationToken cancellationToken = default);
    Task DeleteServerTrackSelectionPreferencesAsync(Guid? libraryId = null, CancellationToken cancellationToken = default);
    Task<VideoPlaybackPolicySettingsDto?> GetServerVideoPlaybackPolicySettingsAsync(CancellationToken cancellationToken = default);
    Task UpdateServerVideoPlaybackPolicySettingsAsync(VideoPlaybackPolicySettingsDto settings, CancellationToken cancellationToken = default);
    Task DeleteServerVideoPlaybackPolicySettingsAsync(CancellationToken cancellationToken = default);
    Task<AudioPlaybackPolicySettingsDto?> GetServerAudioPlaybackPolicySettingsAsync(CancellationToken cancellationToken = default);
    Task UpdateServerAudioPlaybackPolicySettingsAsync(AudioPlaybackPolicySettingsDto settings, CancellationToken cancellationToken = default);
    Task DeleteServerAudioPlaybackPolicySettingsAsync(CancellationToken cancellationToken = default);
}
