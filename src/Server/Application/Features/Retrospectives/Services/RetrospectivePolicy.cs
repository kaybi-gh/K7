using K7.Server.Application.Common;
using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Settings;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Settings;
using K7.Shared.Dtos;

namespace K7.Server.Application.Features.Retrospectives.Services;

/// <summary>The user managing retrospectives in the current request.</summary>
public sealed record RetrospectiveActor(Guid UserId, bool IsAdmin);

/// <summary>
/// Rules shared by every retrospective handler: is the feature on, who has a retrospective,
/// and in which time zone it is read.
/// </summary>
public interface IRetrospectivePolicy
{
    Task<bool> IsEnabledAsync(CancellationToken cancellationToken = default);

    /// <summary>True when retrospectives and their public links are both on.</summary>
    Task<bool> ArePublicLinksEnabledAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// The signed-in user, when retrospectives are on and the user may see stats. Throws otherwise.
    /// </summary>
    Task<RetrospectiveActor> RequireActorAsync(CancellationToken cancellationToken = default);

    /// <summary>True when the account is active and may see stats.</summary>
    Task<bool> HasRetrospectiveAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>The time zone the user lives in, UTC until a client reported one.</summary>
    Task<TimeZoneInfo> GetTimeZoneAsync(Guid userId, CancellationToken cancellationToken = default);
}

public sealed class RetrospectivePolicy(
    IApplicationDbContext context,
    IUser user,
    IIdentityService identityService,
    IServerSettingsService serverSettings,
    IUserSettingsService userSettings) : IRetrospectivePolicy
{
    public async Task<bool> IsEnabledAsync(CancellationToken cancellationToken = default) =>
        (await serverSettings.GetFeatureFlagsAsync(cancellationToken)).RetrospectivesEnabled;

    public async Task<bool> ArePublicLinksEnabledAsync(CancellationToken cancellationToken = default)
    {
        var flags = await serverSettings.GetFeatureFlagsAsync(cancellationToken);
        return flags is { RetrospectivesEnabled: true, RetrospectivePublicLinksEnabled: true };
    }

    public async Task<RetrospectiveActor> RequireActorAsync(CancellationToken cancellationToken = default)
    {
        var userId = await user.GetIdAsync(cancellationToken);
        if (userId is not { } id || string.IsNullOrEmpty(user.IdentityId))
            throw new UnauthorizedAccessException();

        if (!await IsEnabledAsync(cancellationToken))
            throw new UnprocessableEntityException("Retrospectives are disabled on this server.");

        if (!await HasRetrospectiveAsync(id, cancellationToken))
            throw new ForbiddenAccessException();

        var isAdmin = user.IsInRole(Roles.Administrator)
            || await identityService.IsInRoleAsync(user.IdentityId, Roles.Administrator);

        return new RetrospectiveActor(id, isAdmin);
    }

    public async Task<bool> HasRetrospectiveAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var account = await context.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.IsActive, u.DeletedAt })
            .FirstOrDefaultAsync(cancellationToken);

        return account is { IsActive: true, DeletedAt: null }
            && await UserCapabilityEvaluator.HasAsync(
                context,
                identityService,
                userId,
                Capability.CanViewStats,
                cancellationToken);
    }

    public async Task<TimeZoneInfo> GetTimeZoneAsync(Guid userId, CancellationToken cancellationToken = default) =>
        RetrospectivePeriod.ResolveTimeZone(
            await userSettings.GetAsync(userId, UserSettingKeys.TimeZone, cancellationToken));
}

public interface ISharedRetrospectiveProvider
{
    /// <summary>
    /// The retrospective a user shares with the people they chose: the year that just ended
    /// until December, then the current one. Null when retrospectives are off, the user has
    /// none, or nothing was played. The caller checks who may read it.
    /// </summary>
    Task<RetrospectiveDto?> GetLatestAsync(Guid ownerUserId, bool keepImages, CancellationToken cancellationToken = default);
}

public sealed class SharedRetrospectiveProvider(
    IApplicationDbContext context,
    IRetrospectivePolicy policy,
    IRetrospectiveBuilder builder,
    TimeProvider timeProvider) : ISharedRetrospectiveProvider
{
    // A year is told once most of it is behind: from December on, the current one.
    private const int CurrentYearFromMonth = 12;

    public async Task<RetrospectiveDto?> GetLatestAsync(
        Guid ownerUserId,
        bool keepImages,
        CancellationToken cancellationToken = default)
    {
        if (!await policy.IsEnabledAsync(cancellationToken)
            || !await policy.HasRetrospectiveAsync(ownerUserId, cancellationToken))
            return null;

        var timeZone = await policy.GetTimeZoneAsync(ownerUserId, cancellationToken);
        var today = TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), timeZone);
        var preferred = today.Month >= CurrentYearFromMonth ? today.Year : today.Year - 1;
        var fallback = preferred == today.Year ? today.Year - 1 : today.Year;

        foreach (var year in new[] { preferred, fallback })
        {
            var dto = await builder.BuildAsync(ownerUserId, RetrospectivePeriod.ForYear(year, timeZone), cancellationToken);
            if (dto.IsEmpty)
                continue;

            var displayName = await context.Users
                .AsNoTracking()
                .Where(u => u.Id == ownerUserId)
                .Select(u => u.DisplayName)
                .FirstOrDefaultAsync(cancellationToken);

            return dto.ForViewer(displayName, keepImages);
        }

        return null;
    }
}
