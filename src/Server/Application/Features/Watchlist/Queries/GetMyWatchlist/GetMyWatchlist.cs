using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Watchlist.Queries.GetMyWatchlist;

/// <summary>
/// The watchlist of the user, latest first. Each title says whether the server has it now and
/// whether it was requested.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record GetMyWatchlistQuery : IRequest<IReadOnlyList<WatchlistItemDto>>;

public class GetMyWatchlistQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IDiscoveryAccessService accessService,
    ExternalTitleStateResolver stateResolver)
    : IRequestHandler<GetMyWatchlistQuery, IReadOnlyList<WatchlistItemDto>>
{
    private const int MaxItems = 1000;

    public async Task<IReadOnlyList<WatchlistItemDto>> Handle(GetMyWatchlistQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            return [];

        var access = await accessService.GetAsync(cancellationToken);
        if (!access.Watchlist)
            return [];

        var items = await context.WatchlistItems
            .AsNoTracking()
            .Where(i => i.UserId == userId)
            .OrderByDescending(i => i.AddedAt)
            .Take(MaxItems)
            .ToListAsync(cancellationToken);

        var result = new List<WatchlistItemDto>(items.Count);
        foreach (var group in items.GroupBy(i => i.ProviderName))
        {
            var keys = group.Select(i => new ExternalTitleKey(i.MediaType, i.ExternalId)).ToList();
            var states = await stateResolver.ResolveAsync(group.Key, keys, userId, currentUser.SharedProfileId, cancellationToken);
            foreach (var item in group)
            {
                var key = new ExternalTitleKey(item.MediaType, item.ExternalId);
                result.Add(item.ToDto(states.GetAccessibleMediaId(key), states.GetRequestStatus(key)));
            }
        }

        return result.OrderByDescending(i => i.AddedAt).ToList();
    }
}
