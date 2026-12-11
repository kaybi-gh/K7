using System.Text.Json;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Commands.UpdateDiscoverySettings;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Settings;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Json;

namespace K7.Server.Application.Features.MediaRequests.Services;

/// <summary>
/// What an administrator set for one account about its requests: a quota per kind of title,
/// the rights of each family and the kinds of Discover it sees. Kept as one setting of the account, read and written by
/// administrators only. Without it, an account follows the server.
/// </summary>
public sealed class MediaRequestPolicyService(IUserSettingsService userSettings)
{
    private static readonly JsonSerializerOptions _json = K7JsonSerializerOptions.CreateDefault();

    public async Task<UserMediaRequestPolicyDto> GetAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var json = await userSettings.GetAsync(userId, UserSettingKeys.MediaRequestPolicy, cancellationToken);
        if (string.IsNullOrWhiteSpace(json))
            return new UserMediaRequestPolicyDto();

        try
        {
            return Normalize(JsonSerializer.Deserialize<UserMediaRequestPolicyDto>(json, _json));
        }
        catch (JsonException)
        {
            // A value that cannot be read is no override: the account follows the server.
            return new UserMediaRequestPolicyDto();
        }
    }

    /// <summary>Saves the policy. One that differs from the server in nothing is removed.</summary>
    public async Task SetAsync(Guid userId, UserMediaRequestPolicyDto policy, CancellationToken cancellationToken = default)
    {
        var normalized = Normalize(policy);
        if (normalized.IsDefault)
        {
            await userSettings.RemoveAsync(userId, UserSettingKeys.MediaRequestPolicy, cancellationToken);
            return;
        }

        await userSettings.SetAsync(
            userId, UserSettingKeys.MediaRequestPolicy, JsonSerializer.Serialize(normalized, _json), cancellationToken);
    }

    /// <summary>
    /// The rights of the account in the family of <paramref name="mediaType"/>: its own when an
    /// administrator set some, else those of the server. An administrator has every right.
    /// </summary>
    public async Task<IReadOnlyList<string>> GetRightsAsync(
        Guid userId,
        MediaType mediaType,
        DiscoveryAccess access,
        CancellationToken cancellationToken = default)
    {
        var family = MediaRequestRights.FamilyOf(mediaType);
        if (family.Count == 0 || access.IsAdministrator)
            return family;

        var policy = await GetAsync(userId, cancellationToken);
        var rights = mediaType switch
        {
            MediaType.Movie => policy.MovieRights ?? access.Settings.DefaultRequestRights.Movies,
            MediaType.Serie => policy.SerieRights ?? access.Settings.DefaultRequestRights.Series,
            _ => policy.MusicRights ?? access.Settings.DefaultRequestRights.Music
        };
        return MediaRequestRights.Normalize(rights, family);
    }

    /// <summary>
    /// The kinds of Discover the account sees (<see cref="MediaRequestRights.Discover"/>): its own
    /// when an administrator set some, else every kind. An administrator sees every kind. What
    /// the server suggests narrows it again (<see cref="DiscoveryAccess.CanDiscover"/>).
    /// </summary>
    public async Task<IReadOnlyList<string>> GetDiscoverRightsAsync(
        Guid userId, bool isAdministrator, CancellationToken cancellationToken = default)
    {
        if (isAdministrator)
            return MediaRequestRights.Discover;

        var policy = await GetAsync(userId, cancellationToken);
        return policy.DiscoverRights ?? MediaRequestRights.Discover;
    }

    /// <summary>
    /// The advanced rights of the account (<see cref="MediaRequestRights.Advanced"/>): its own
    /// when an administrator set some, else those of the server. An administrator has them all.
    /// </summary>
    public async Task<IReadOnlyList<string>> GetAdvancedRightsAsync(
        Guid userId, DiscoveryAccess access, CancellationToken cancellationToken = default)
    {
        if (access.IsAdministrator)
            return MediaRequestRights.Advanced;

        var policy = await GetAsync(userId, cancellationToken);
        return MediaRequestRights.Normalize(policy.AdvancedRights ?? access.Settings.DefaultRequestRights.Advanced, MediaRequestRights.Advanced);
    }

    /// <summary>
    /// The kinds whose requests of the account are accepted at once
    /// (<see cref="MediaRequestRights.AutoApproval"/>): its own when an administrator set some,
    /// else those of the server. An administrator has them all.
    /// </summary>
    public async Task<IReadOnlyList<string>> GetAutoApprovalRightsAsync(
        Guid userId, DiscoveryAccess access, CancellationToken cancellationToken = default)
    {
        if (access.IsAdministrator)
            return MediaRequestRights.AutoApproval;

        var policy = await GetAsync(userId, cancellationToken);
        return MediaRequestRights.Normalize(policy.AutoApprovalRights ?? access.Settings.DefaultAutoApproval(), MediaRequestRights.AutoApproval);
    }

    /// <summary>True when the account holds the auto-approval right of this kind of title.</summary>
    public async Task<bool> AutoApprovesAsync(
        Guid userId, MediaType mediaType, DiscoveryAccess access, CancellationToken cancellationToken = default) =>
        access.IsAdministrator
        || (MediaRequestRights.AutoApprovalOf(mediaType) is { } right
            && (await GetAutoApprovalRightsAsync(userId, access, cancellationToken)).Contains(right));

    /// <summary>
    /// The request is accepted without an administrator when the account asks for it or joins
    /// it: the account is one, or holds the auto-approval right of the kind. Following what an
    /// artist releases always waits for an administrator, unless one asks.
    /// </summary>
    public async Task<bool> ApprovesAtOnceAsync(
        Guid userId, MediaRequest request, DiscoveryAccess access, CancellationToken cancellationToken = default) =>
        access.IsAdministrator
        || (!request.FollowNewReleases && await AutoApprovesAsync(userId, request.MediaType, access, cancellationToken));

    /// <summary>True when the account may choose the quality profile of its requests.</summary>
    public async Task<bool> MayChooseProfileAsync(Guid userId, DiscoveryAccess access, CancellationToken cancellationToken = default) =>
        (await GetAdvancedRightsAsync(userId, access, cancellationToken)).Contains(MediaRequestRights.ProfileChoice);

    /// <summary>True when the rights of the account cover every value the request needs.</summary>
    public async Task<bool> AllowsAsync(
        Guid userId,
        MediaType mediaType,
        MediaRequestOptions? options,
        DiscoveryAccess access,
        CancellationToken cancellationToken = default) =>
        await RefusalAsync(userId, mediaType, options, access, cancellationToken) is null;

    /// <summary>
    /// The kinds of release (<see cref="MusicReleaseKinds.Requestable"/>) the account may ask for,
    /// by one album, with an artist or by a follow: every kind for an administrator, and when its
    /// music rights name none (<see cref="MediaRequestRights.ReleaseKindsOf"/>).
    /// </summary>
    public async Task<IReadOnlyList<string>> GetReleaseKindsAsync(
        Guid userId,
        DiscoveryAccess access,
        CancellationToken cancellationToken = default) =>
        MediaRequestRights.ReleaseKindsOf(await GetRightsAsync(userId, MediaType.MusicAlbum, access, cancellationToken));

    /// <summary>
    /// Why the rights of the account do not cover the request: the code of the first value it
    /// misses (<see cref="MediaRequestErrorCodes.NotAllowedFor"/>). Null when they cover it.
    /// </summary>
    public async Task<string?> RefusalAsync(
        Guid userId,
        MediaType mediaType,
        MediaRequestOptions? options,
        DiscoveryAccess access,
        CancellationToken cancellationToken = default)
    {
        var required = MediaRequestRights.Required(mediaType, options);
        if (required.Count == 0 || access.IsAdministrator)
            return null;

        var rights = await GetRightsAsync(userId, mediaType, access, cancellationToken);
        return required.FirstOrDefault(right => !rights.Contains(right)) is { } missing
            ? MediaRequestErrorCodes.NotAllowedFor(missing)
            : null;
    }

    /// <summary>
    /// The quota that applies to the account for this kind of title. Null when there is no
    /// limit: an administrator, an account set unlimited, or a server limit of 0.
    /// </summary>
    public async Task<MediaRequestQuotaDto?> GetQuotaAsync(
        Guid userId,
        MediaType mediaType,
        DiscoveryAccess access,
        CancellationToken cancellationToken = default)
    {
        if (access.IsAdministrator)
            return null;

        var policy = await GetAsync(userId, cancellationToken);
        var own = policy.QuotaOf(MediaRequestQuotaKinds.Of(mediaType));
        var quota = own.Mode switch
        {
            MediaRequestQuotaMode.Unlimited => null,
            MediaRequestQuotaMode.Custom => new MediaRequestQuotaDto { Limit = own.Limit, Days = own.Days },
            _ => access.Settings.Quota(mediaType)
        };

        return quota is { Limit: > 0 } ? quota : null;
    }

    /// <summary>
    /// Known kinds and known rights only; a quota that follows the server is not kept, nor are
    /// Discover rights that hold every kind, which is what the server gives. An
    /// unlimited quota keeps no limit but keeps its period, which counts nothing and is only
    /// there to read back what the administrator typed; a period out of bounds becomes the
    /// default one.
    /// </summary>
    public static UserMediaRequestPolicyDto Normalize(UserMediaRequestPolicyDto? policy) =>
        new()
        {
            Quotas = (policy?.Quotas ?? [])
                .Where(entry => MediaRequestQuotaKinds.All.Contains(entry.Key)
                    && entry.Value is { Mode: MediaRequestQuotaMode.Custom or MediaRequestQuotaMode.Unlimited })
                .ToDictionary(
                    entry => entry.Key,
                    entry => entry.Value.Mode == MediaRequestQuotaMode.Unlimited
                        ? Unlimited(entry.Value.Days)
                        : entry.Value),
            MovieRights = policy?.MovieRights is { } movieRights ? MediaRequestRights.Normalize(movieRights, MediaRequestRights.Movies) : null,
            MusicRights = policy?.MusicRights is { } rights ? MediaRequestRights.Normalize(rights, MediaRequestRights.Music) : null,
            SerieRights = policy?.SerieRights is { } serieRights ? MediaRequestRights.Normalize(serieRights, MediaRequestRights.Series) : null,
            AdvancedRights = policy?.AdvancedRights is { } advanced ? MediaRequestRights.Normalize(advanced, MediaRequestRights.Advanced) : null,
            AutoApprovalRights = policy?.AutoApprovalRights is { } auto ? MediaRequestRights.Normalize(auto, MediaRequestRights.AutoApproval) : null,
            DiscoverRights = OwnDiscoverRights(policy?.DiscoverRights)
        };

    private static List<string>? OwnDiscoverRights(List<string>? rights)
    {
        if (rights is null)
            return null;

        var normalized = MediaRequestRights.Normalize(rights, MediaRequestRights.Discover);
        return normalized.Count == MediaRequestRights.Discover.Count ? null : normalized;
    }

    private static MediaRequestQuotaOverrideDto Unlimited(int days) =>
        days is >= 1 and <= UpdateDiscoverySettingsCommandValidator.MaxQuotaDays
            ? new MediaRequestQuotaOverrideDto { Mode = MediaRequestQuotaMode.Unlimited, Days = days }
            : new MediaRequestQuotaOverrideDto { Mode = MediaRequestQuotaMode.Unlimited };
}
