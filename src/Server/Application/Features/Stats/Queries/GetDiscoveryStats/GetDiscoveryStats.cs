using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Stats.Queries.GetDiscoveryStats;

/// <summary>
/// Figures about media requests and wishes. Without <paramref name="GlobalStats"/> they
/// are the ones of the signed-in account. With it they cover the whole server, or one account
/// when <paramref name="UserId"/> is given, and only an administrator may ask.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record GetDiscoveryStatsQuery(
    string Period = "month",
    Guid? UserId = null,
    bool GlobalStats = false,
    DateTime? From = null,
    DateTime? To = null) : IRequest<DiscoveryStatsDto>;

public class GetDiscoveryStatsQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IDiscoveryAccessService accessService,
    ExternalTitleStateResolver stateResolver,
    TimeProvider timeProvider,
    AccountNameResolver accountNames)
    : IRequestHandler<GetDiscoveryStatsQuery, DiscoveryStatsDto>
{
    public const int TopCount = 10;

    // A longer period is counted by month: a point per day would not read.
    private const int DailyBucketMaxDays = 92;

    public async Task<DiscoveryStatsDto> Handle(GetDiscoveryStatsQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } currentUserId)
            throw new ForbiddenAccessException();

        var access = await accessService.GetAsync(cancellationToken);
        if (request.GlobalStats && !access.IsAdministrator)
            throw new ForbiddenAccessException();

        // Server figures follow the switches of the server; the ones of an account follow what
        // that account may use.
        var requestsOn = request.GlobalStats ? access.Settings.RequestsEnabled : access.Requests;
        var targetUserId = request.GlobalStats ? request.UserId : currentUserId;
        var wholeServer = targetUserId is null;

        var now = timeProvider.GetUtcNow();
        var (since, until) = GetRange(request, now);

        // The albums an artist request brought at once are that one request. An album a follow
        // asked for later is a request of its own.
        var requestsQuery = context.MediaRequests.AsNoTracking().Where(r => r.ParentRequestId == null || r.FromFollow);
        if (targetUserId is { } userId)
            requestsQuery = requestsQuery.Where(r => r.UserId == userId);

        // Requests made while they were allowed still count after the feature is turned off.
        var requestsShown = requestsOn || await requestsQuery.AnyAsync(cancellationToken);

        var requests = requestsShown
            ? await requestsQuery
                .Select(r => new RequestRow(
                    r.UserId,
                    r.MediaType,
                    r.ProviderName,
                    r.ExternalId,
                    r.Title,
                    r.ReleaseYear,
                    r.Status,
                    r.RequestedAt,
                    r.AvailableAt,
                    r.FulfillerName,
                    r.FollowNewReleases))
                .ToListAsync(cancellationToken)
            : [];

        // Wishes are a kind of collection, always there: the titles of the provider they keep,
        // whether they reached the catalog since or not.
        var wishQuery = context.CollectionItems
            .AsNoTracking()
            .Where(i => i.Collection.Kind == CollectionKind.Wishes
                && i.Collection.UserId != null
                && i.ExternalId != null
                && i.ProviderName != null
                && i.ExternalMediaType != null);
        if (targetUserId is { } wishUserId)
            wishQuery = wishQuery.Where(i => i.Collection.UserId == wishUserId);

        var wishes = (await wishQuery
                .Select(i => new WishRow(
                    i.Collection.UserId!.Value,
                    i.ExternalMediaType!.Value,
                    i.ProviderName!,
                    i.ExternalId!,
                    i.ExternalTitle ?? string.Empty,
                    i.ExternalYear))
                .ToListAsync(cancellationToken))
            .DistinctBy(i => (i.UserId, i.Key))
            .ToList();

        var inCatalog = await FindCatalogTitlesAsync(requests, wishes, currentUserId, cancellationToken);

        // The dates are compared here: both databases do not order DateTimeOffset the same way.
        var inPeriod = requests
            .Where(r => (since is null || r.RequestedAt >= since) && (until is null || r.RequestedAt <= until))
            .Select(r => r with { Status = EffectiveStatus(r, inCatalog) })
            .ToList();

        var accepted = inPeriod.Where(r => r.Status is MediaRequestStatus.Approved or MediaRequestStatus.Available).ToList();
        var delays = inPeriod
            .Where(r => r.AvailableAt is not null && r.AvailableAt >= r.RequestedAt)
            .Select(r => (r.AvailableAt!.Value - r.RequestedAt).TotalHours)
            .ToList();

        var wishTitles = wishes.Select(i => i.Key).Distinct().ToList();

        // The names of the accounts that asked most, in one batch: the display name, else the
        // name of the identity store.
        var topRequesters = wholeServer
            ? inPeriod
                .GroupBy(r => r.UserId)
                .Select(g => (UserId: g.Key, Count: g.Count()))
                .ToList()
            : [];
        var names = await accountNames.ResolveAsync(topRequesters.Select(r => r.UserId), cancellationToken);

        return new DiscoveryStatsDto
        {
            RequestsShown = requestsShown,
            WishesShown = wishTitles.Count > 0,
            TotalRequests = inPeriod.Count,
            RequestsByStatus = inPeriod
                .GroupBy(r => r.Status)
                .Select(g => new DiscoveryStatusCountDto(g.Key, g.Count()))
                .OrderByDescending(s => s.Count)
                .ThenBy(s => s.Status)
                .ToList(),
            MovieRequests = inPeriod.Count(r => r.MediaType == MediaType.Movie),
            SerieRequests = inPeriod.Count(r => r.MediaType == MediaType.Serie),
            AlbumRequests = inPeriod.Count(r => r.MediaType == MediaType.MusicAlbum),
            ArtistRequests = inPeriod.Count(r => r.MediaType == MediaType.MusicArtist),
            FollowedArtists = requests.Count(r => r.IsFollowing),
            AvailableRequests = inPeriod.Count(r => r.Status == MediaRequestStatus.Available),
            AutomaticRequests = accepted.Count(r => !string.IsNullOrEmpty(r.FulfillerName)),
            ManualRequests = accepted.Count(r => string.IsNullOrEmpty(r.FulfillerName)),
            AverageHoursToAvailable = delays.Count > 0 ? Math.Round(delays.Average(), 1) : null,
            RequestsOverTime = BuildTimeline(inPeriod, since, until ?? now),
            TopRequesters = topRequesters
                .Select(r => new DiscoveryRequesterCountDto(r.UserId, names.GetValueOrDefault(r.UserId) ?? string.Empty, r.Count))
                .OrderByDescending(r => r.Count)
                .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
                .Take(TopCount)
                .ToList(),
            MostWanted = wholeServer ? BuildMostWanted(inPeriod, wishes, inCatalog) : [],
            WishTitles = wishTitles.Count,
            WishesInCatalog = wishTitles.Count(inCatalog.Contains)
        };
    }

    private static (DateTimeOffset? Since, DateTimeOffset? Until) GetRange(GetDiscoveryStatsQuery request, DateTimeOffset now)
    {
        if (request.Period == "custom")
        {
            return (
                request.From is { } from ? ToUtc(from) : null,
                request.To is { } to ? ToUtc(to) : null);
        }

        DateTimeOffset? since = request.Period switch
        {
            "week" => now.AddDays(-7),
            "month" => now.AddMonths(-1),
            "year" => now.AddYears(-1),
            _ => null
        };
        return (since, null);
    }

    // A date that names no time zone is read as UTC, as it is everywhere else in the
    // statistics. Reading it in the time zone of the server would shift the period by the
    // offset of whichever machine the server runs on.
    private static DateTimeOffset ToUtc(DateTime value) =>
        new(value.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(value, DateTimeKind.Utc) : value.ToUniversalTime());

    private async Task<HashSet<TitleKey>> FindCatalogTitlesAsync(
        List<RequestRow> requests, List<WishRow> wishes, Guid userId, CancellationToken cancellationToken)
    {
        var keys = requests.Select(r => r.Key).Concat(wishes.Select(i => i.Key)).Distinct().ToList();
        var inCatalog = new HashSet<TitleKey>();
        foreach (var provider in keys.GroupBy(k => k.ProviderName))
        {
            var states = await stateResolver.ResolveAsync(
                provider.Key,
                provider.Select(k => new ExternalTitleKey(k.MediaType, k.ExternalId)).ToList(),
                userId,
                currentUser.SharedProfileId,
                cancellationToken);
            inCatalog.UnionWith(provider.Where(k => states.IsInCatalog(new ExternalTitleKey(k.MediaType, k.ExternalId))));
        }

        return inCatalog;
    }

    // Same reading as everywhere else: an open request whose title reached the catalog is
    // available, even before its row is updated.
    private static MediaRequestStatus EffectiveStatus(RequestRow request, HashSet<TitleKey> inCatalog)
    {
        var open = request.Status is MediaRequestStatus.Pending or MediaRequestStatus.Approved or MediaRequestStatus.Failed;
        // The server having an artist says nothing of the albums that were asked for.
        return open && request.MediaType != MediaType.MusicArtist && inCatalog.Contains(request.Key)
            ? MediaRequestStatus.Available
            : request.Status;
    }

    private static List<DiscoveryStatsPointDto> BuildTimeline(List<RequestRow> requests, DateTimeOffset? since, DateTimeOffset until)
    {
        if (requests.Count == 0)
            return [];

        var first = DateOnly.FromDateTime((since ?? requests.Min(r => r.RequestedAt)).UtcDateTime);
        var last = DateOnly.FromDateTime(until.UtcDateTime);
        if (last < first)
            return [];

        var byMonth = last.DayNumber - first.DayNumber > DailyBucketMaxDays;
        DateOnly Bucket(DateOnly day) => byMonth ? new DateOnly(day.Year, day.Month, 1) : day;

        var counts = requests
            .GroupBy(r => Bucket(DateOnly.FromDateTime(r.RequestedAt.UtcDateTime)))
            .ToDictionary(g => g.Key, g => g.Count());

        // Every bucket of the period is listed, the empty ones too, so the curve keeps its scale.
        var points = new List<DiscoveryStatsPointDto>();
        for (var day = Bucket(first); day <= last; day = byMonth ? day.AddMonths(1) : day.AddDays(1))
            points.Add(new DiscoveryStatsPointDto(day, counts.GetValueOrDefault(day)));

        return points;
    }

    private static List<DiscoveryWantedTitleDto> BuildMostWanted(
        List<RequestRow> requests, List<WishRow> wishes, HashSet<TitleKey> inCatalog)
    {
        // A declined request is not a wish the server still has to answer.
        var wanted = requests
            .Where(r => r.Status != MediaRequestStatus.Declined)
            .Select(r => (r.Key, r.UserId, r.Title, r.ReleaseYear))
            .Concat(wishes.Select(i => (i.Key, i.UserId, i.Title, i.ReleaseYear)));

        return wanted
            .Where(w => !inCatalog.Contains(w.Key))
            .GroupBy(w => w.Key)
            .Select(g => new DiscoveryWantedTitleDto
            {
                MediaType = g.Key.MediaType,
                ExternalId = g.Key.ExternalId,
                Title = g.First().Title,
                ReleaseYear = g.First().ReleaseYear,
                UserCount = g.Select(w => w.UserId).Distinct().Count()
            })
            .OrderByDescending(t => t.UserCount)
            .ThenBy(t => t.Title, StringComparer.OrdinalIgnoreCase)
            .Take(TopCount)
            .ToList();
    }

    private readonly record struct TitleKey(string ProviderName, MediaType MediaType, string ExternalId);

    private sealed record RequestRow(
        Guid UserId,
        MediaType MediaType,
        string ProviderName,
        string ExternalId,
        string Title,
        int? ReleaseYear,
        MediaRequestStatus Status,
        DateTimeOffset RequestedAt,
        DateTimeOffset? AvailableAt,
        string? FulfillerName,
        bool FollowNewReleases)
    {
        public bool IsFollowing =>
            MediaType == MediaType.MusicArtist
            && FollowNewReleases
            && Status is MediaRequestStatus.Approved or MediaRequestStatus.Available or MediaRequestStatus.Failed;

        public TitleKey Key => new(ProviderName, MediaType, ExternalId);
    }

    private sealed record WishRow(
        Guid UserId, MediaType MediaType, string ProviderName, string ExternalId, string Title, int? ReleaseYear)
    {
        public TitleKey Key => new(ProviderName, MediaType, ExternalId);
    }
}
