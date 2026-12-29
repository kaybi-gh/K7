using K7.Shared.Dtos;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Dtos.SharedProfiles;
using K7.Shared.Theming;

namespace K7.Shared.Interfaces;

public interface IServerInfoService
{
    Task<AboutInfoDto?> GetAboutInfoAsync(CancellationToken cancellationToken = default);
    Task<ServerInfoDto?> GetServerInfoAsync(CancellationToken cancellationToken = default);
    Task<AuthenticationInfoDto?> GetAuthenticationInfoAsync(CancellationToken cancellationToken = default);
    Task<PasswordPolicyDto> GetPasswordPolicyAsync(CancellationToken cancellationToken = default);
    Task UpdatePasswordPolicyAsync(PasswordPolicyDto policy, CancellationToken cancellationToken = default);
    Task<WatchStatsDto?> GetWatchStatsAsync(string? mediaType = null, string period = "month", DateTime? from = null, DateTime? to = null, string? timeZoneId = null, CancellationToken cancellationToken = default);
    Task<PlaybackHistoryPageDto?> GetPlaybackHistoryAsync(int page = 1, int pageSize = 25, string? mediaType = null, string period = "month", DateTime? from = null, DateTime? to = null, string? q = null, CancellationToken cancellationToken = default);
    Task ReassignPlaybackHistoryAsync(Guid referenceId, Guid? sharedProfileId, CancellationToken cancellationToken = default);
    Task DeletePlaybackHistoryAsync(Guid referenceId, CancellationToken cancellationToken = default);
    Task ReassignAdminPlaybackHistoryAsync(Guid referenceId, Guid? sharedProfileId, CancellationToken cancellationToken = default);
    Task DeleteAdminPlaybackHistoryAsync(Guid referenceId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SharedProfileDto>> GetAdminSharedProfilesAsync(CancellationToken cancellationToken = default);
    Task<List<LiteMediaDto>?> GetMusicRadioAsync(string radioType, Guid[]? libraryIds = null, Guid[]? libraryGroupIds = null, Guid? seedTrackId = null, Guid? seedArtistId = null, string? genre = null, int limit = 50, Guid[]? excludeIds = null, CancellationToken cancellationToken = default);
    Task UpdateDefaultLanguageAsync(string language, CancellationToken cancellationToken = default);
    Task UpdateDefaultThemeAsync(string theme, CancellationToken cancellationToken = default);
    Task UpdateServerThemesAsync(IReadOnlyList<CustomThemeDto> themes, CancellationToken cancellationToken = default);
    Task UpdateDefaultCardStyleAsync(MediaCardPreferencesDto cards, CancellationToken cancellationToken = default);
    Task UpdateDefaultSkinsAsync(ServerSkinsDto skins, CancellationToken cancellationToken = default);
    Task<List<ActiveStreamDto>?> GetActiveStreamsAsync(CancellationToken cancellationToken = default);
    Task<ServerMetricsHistoryDto?> GetServerMetricsAsync(CancellationToken cancellationToken = default);

    /// <summary>What takes the room on each disk. Null from a server that does not know it.</summary>
    Task<DiskUsageDto?> GetDiskUsageAsync(CancellationToken cancellationToken = default);

    /// <summary>Reads the disks again. The files of K7 are counted aside, see <see cref="DiskUsageDto.IsMeasuring"/>.</summary>
    Task RefreshDiskUsageAsync(CancellationToken cancellationToken = default);
    Task<PlaybackHistoryPageDto?> GetAdminPlaybackHistoryAsync(int page = 1, int pageSize = 25, string? mediaType = null, Guid? userId = null, string period = "all", DateTime? from = null, DateTime? to = null, string? q = null, CancellationToken cancellationToken = default);
    Task<WatchStatsDto?> GetAdminWatchStatsAsync(string? mediaType = null, string period = "month", Guid? userId = null, DateTime? from = null, DateTime? to = null, string? timeZoneId = null, CancellationToken cancellationToken = default);

    /// <summary>Requests and wishes figures of the signed-in account. Null when it may not read them.</summary>
    Task<DiscoveryStatsDto?> GetDiscoveryStatsAsync(string period = "month", DateTime? from = null, DateTime? to = null, CancellationToken cancellationToken = default);

    /// <summary>Requests and wishes figures of the whole server, or of one account when <paramref name="userId"/> is given.</summary>
    Task<DiscoveryStatsDto?> GetAdminDiscoveryStatsAsync(string period = "month", Guid? userId = null, DateTime? from = null, DateTime? to = null, CancellationToken cancellationToken = default);
}
