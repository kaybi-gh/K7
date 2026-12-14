using K7.Server.Application.Common;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Application.Features.Restrictions.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Services;

/// <summary>What one account may do with titles outside the catalog.</summary>
/// <param name="Discover">
/// The account sees Discover: the server suggests a kind the account sees, its capability is
/// on, and it did not hide the page nor every kind it may see (<see cref="Visibility"/>).
/// </param>
/// <param name="CanBrowse">
/// The account may keep a title that is not in the catalog in a wish collection. Opening the page
/// of such a title needs Discover of its kind (<see cref="CanDiscover"/>).
/// </param>
/// <param name="AgeGate">When set, titles above the age of the viewer are hidden.</param>
public sealed record DiscoveryAccess(
    bool Discover,
    bool Requests,
    bool CanBrowse,
    bool IsAdministrator,
    AgeRestrictionGate? AgeGate,
    DiscoverySettingsDto Settings)
{
    public static DiscoveryAccess None { get; } = new(false, false, false, false, null, new DiscoverySettingsDto());

    /// <summary>
    /// The account may report a problem on a media of the catalog. Problems are about what the
    /// account can already open, so a restriction profile does not keep it out.
    /// </summary>
    public bool Issues { get; init; }

    /// <summary>
    /// The kinds of Discover the account sees (<see cref="MediaRequestRights.Discover"/>): its
    /// own when an administrator chose some, which may hold a kind the server does not suggest
    /// by default, else the kinds the server suggests. Null reads the settings of the server.
    /// </summary>
    public IReadOnlyCollection<string>? DiscoverRights { get; init; }

    /// <summary>
    /// The account may see Discover, whatever it chose to see of it: its settings offer the page
    /// and the kinds of <see cref="AllowedDiscoverRights"/>.
    /// </summary>
    public bool DiscoverAllowed { get; init; }

    /// <summary>
    /// The kinds of Discover the account may pick: those an administrator gives it, else those
    /// the server suggests; every kind for an administrator. Empty while Discover is not allowed.
    /// </summary>
    public IReadOnlyList<string> AllowedDiscoverRights { get; init; } = [];

    /// <summary>The kinds shown while the account hides none of its own: all it may see, or what the server suggests to an administrator.</summary>
    public IReadOnlyList<string> DefaultDiscoverRights { get; init; } = [];

    /// <summary>What the account chose to see of Discover.</summary>
    public DiscoveryVisibilityDto Visibility { get; init; } = new();

    /// <summary>
    /// Titles of this kind are suggested to the account: Discover is on for it and the kind is
    /// one it sees, its own choice first, else what the server suggests.
    /// </summary>
    public bool CanDiscover(MediaType mediaType) =>
        Discover
        && MediaRequestRights.DiscoverOf(mediaType) is { } right
        && (DiscoverRights?.Contains(right) ?? Settings.Discovers(mediaType));

    /// <summary>The account may ask for a title of this kind.</summary>
    public bool CanRequest(MediaType mediaType) => Requests && Settings.Requests(mediaType);

    /// <summary>
    /// The account may start or join a request of this kind: requests start from the page of a
    /// title, which belongs to Discover, so Discover of the kind has to be on too.
    /// </summary>
    public bool CanStartRequest(MediaType mediaType) => CanRequest(mediaType) && CanDiscover(mediaType);

    /// <summary>
    /// Why the account may not start a request of this kind (<see cref="MediaRequestErrorCodes"/>):
    /// requests off first, else Discover off. Null when it may.
    /// </summary>
    public string? StartRefusal(MediaType mediaType) =>
        !CanRequest(mediaType) ? MediaRequestErrorCodes.RequestsOff
        : !CanDiscover(mediaType) ? MediaRequestErrorCodes.DiscoverOff
        : null;

    /// <summary>
    /// The account may complete a series the catalog has: ask for the seasons the server misses
    /// and follow it. That is an action of the catalog, not of Discover, so only the requests of
    /// series have to be on; the caller checks that the account may open the series.
    /// </summary>
    public bool CanCompleteSerie => CanRequest(MediaType.Serie);
}

public interface IDiscoveryAccessService
{
    /// <summary>Access of the signed-in account. Everything is off when nobody is signed in.</summary>
    Task<DiscoveryAccess> GetAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Access of an account that is not the one signed in: what a background check needs
    /// before it asks for a title in the name of an account. What the account chose to see of
    /// Discover is a choice of display and does not count.
    /// </summary>
    Task<DiscoveryAccess> GetForAsync(Guid userId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Combines the server settings, the role and capabilities of the account and its content
/// restrictions. An age restriction filters titles by certification. A restriction profile is
/// made of rules on catalog fields that cannot be checked on a title the server does not have,
/// so an account under one is kept out. The kinds of Discover the server suggests are a default:
/// the kinds an administrator gave the account replace them, so a kind can be kept for a few
/// accounts only. An administrator may see every kind, those the server suggests by default.
/// The account then narrows what it may see (<see cref="DiscoveryVisibilityDto"/>): it hides
/// the page or some kinds. Without any kind, Discover is off for the account.
/// </summary>
public sealed class DiscoveryAccessService(
    IApplicationDbContext context,
    IUser currentUser,
    IIdentityService identityService,
    MediaAccessFilter mediaAccessFilter,
    IDiscoverySettingsService settingsService,
    MediaRequestPolicyService policyService,
    DiscoveryPreferencesService preferencesService) : IDiscoveryAccessService
{
    public Task<DiscoveryAccess> GetAsync(CancellationToken cancellationToken = default) =>
        currentUser.Id is { } userId
            ? GetAsync(userId, currentUser.SharedProfileId, ownChoice: true, cancellationToken)
            : Task.FromResult(DiscoveryAccess.None);

    public Task<DiscoveryAccess> GetForAsync(Guid userId, CancellationToken cancellationToken = default) =>
        GetAsync(userId, sharedProfileId: null, ownChoice: false, cancellationToken);

    private async Task<DiscoveryAccess> GetAsync(Guid userId, Guid? sharedProfileId, bool ownChoice, CancellationToken cancellationToken)
    {
        var settings = await settingsService.GetAsync(cancellationToken);
        var role = await UserCapabilityEvaluator.GetRoleAsync(context, identityService, userId, cancellationToken);
        if (role is not (Roles.User or Roles.Administrator))
            return DiscoveryAccess.None with { Settings = settings };

        var gates = await mediaAccessFilter.GetContentGatesAsync(userId, sharedProfileId, cancellationToken);
        var underProfile = gates.RestrictionProfile is { RuleFilter.Items.Count: > 0 };

        var isAdministrator = role == Roles.Administrator;
        var suggested = settings.SuggestedDiscoverRights();
        var discover = settings.DiscoverEnabled
            && !underProfile
            && await UserCapabilityEvaluator.HasForRoleAsync(context, userId, role, Capability.CanDiscover, cancellationToken);
        IReadOnlyList<string> discoverRights = suggested;
        IReadOnlyList<string> allowedRights = [];
        IReadOnlyList<string> defaultRights = [];
        var visibility = new DiscoveryVisibilityDto();
        var discoverAllowed = false;
        if (discover)
        {
            // An administrator may see every kind, and sees what the server suggests until it
            // chooses; an account sees every kind it is given until it hides some.
            allowedRights = isAdministrator
                ? MediaRequestRights.Discover
                : await policyService.GetDiscoverRightsAsync(userId, cancellationToken) ?? suggested;
            defaultRights = isAdministrator ? suggested : allowedRights;
            discoverAllowed = allowedRights.Count > 0;
            if (ownChoice)
                visibility = await preferencesService.GetVisibilityAsync(userId, cancellationToken);

            discoverRights = visibility.Hidden ? [] : visibility.Shown(allowedRights, defaultRights);
            discover = discoverRights.Count > 0;
        }
        var requests = settings.RequestsEnabled
            && (settings.MovieRequestsEnabled || settings.SerieRequestsEnabled || settings.MusicRequestsEnabled)
            && !underProfile
            && await UserCapabilityEvaluator.HasForRoleAsync(context, userId, role, Capability.CanRequestMedia, cancellationToken);
        var issues = settings.IssuesEnabled
            && await UserCapabilityEvaluator.HasForRoleAsync(context, userId, role, Capability.CanReportIssues, cancellationToken);

        // Wishes are a kind of collection, which every account of these roles may keep: the page
        // of a title outside the catalog is always open to it, unless rules of a profile apply.
        return new DiscoveryAccess(
            discover,
            requests,
            CanBrowse: !underProfile,
            isAdministrator,
            gates.AgeGate,
            settings)
        {
            Issues = issues,
            DiscoverRights = discoverRights,
            DiscoverAllowed = discoverAllowed,
            AllowedDiscoverRights = allowedRights,
            DefaultDiscoverRights = defaultRights,
            Visibility = visibility
        };
    }
}
