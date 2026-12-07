using K7.Server.Application.Common;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.Restrictions.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Services;

/// <summary>What one account may do with titles outside the catalog.</summary>
/// <param name="CanBrowse">The account may open the page of a title that is not in the catalog.</param>
/// <param name="AgeGate">When set, titles above the age of the viewer are hidden.</param>
public sealed record DiscoveryAccess(
    bool Watchlist,
    bool Discover,
    bool Requests,
    bool CanBrowse,
    bool IsAdministrator,
    AgeRestrictionGate? AgeGate,
    DiscoverySettingsDto Settings)
{
    public static DiscoveryAccess None { get; } = new(false, false, false, false, false, null, new DiscoverySettingsDto());
}

public interface IDiscoveryAccessService
{
    /// <summary>Access of the signed-in account. Everything is off when nobody is signed in.</summary>
    Task<DiscoveryAccess> GetAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Combines the server settings, the role and capabilities of the account and its content
/// restrictions. An age restriction filters titles by certification. A restriction profile is
/// made of rules on catalog fields that cannot be checked on a title the server does not have,
/// so an account under one is kept out.
/// </summary>
public sealed class DiscoveryAccessService(
    IApplicationDbContext context,
    IUser currentUser,
    IIdentityService identityService,
    MediaAccessFilter mediaAccessFilter,
    IDiscoverySettingsService settingsService) : IDiscoveryAccessService
{
    public async Task<DiscoveryAccess> GetAsync(CancellationToken cancellationToken = default)
    {
        if (currentUser.Id is not { } userId)
            return DiscoveryAccess.None;

        var settings = await settingsService.GetAsync(cancellationToken);
        var role = await UserCapabilityEvaluator.GetRoleAsync(context, identityService, userId, cancellationToken);
        if (role is not (Roles.User or Roles.Administrator))
            return DiscoveryAccess.None with { Settings = settings };

        var gates = await mediaAccessFilter.GetContentGatesAsync(userId, currentUser.SharedProfileId, cancellationToken);
        var underProfile = gates.RestrictionProfile is { RuleFilter.Items.Count: > 0 };

        var watchlist = settings.WatchlistEnabled;
        var discover = settings.DiscoverEnabled
            && !underProfile
            && await UserCapabilityEvaluator.HasForRoleAsync(context, userId, role, Capability.CanDiscover, cancellationToken);
        var requests = settings.RequestsEnabled
            && !underProfile
            && await UserCapabilityEvaluator.HasForRoleAsync(context, userId, role, Capability.CanRequestMedia, cancellationToken);

        return new DiscoveryAccess(
            watchlist,
            discover,
            requests,
            CanBrowse: !underProfile && (watchlist || discover || requests),
            IsAdministrator: role == Roles.Administrator,
            gates.AgeGate,
            settings);
    }
}
