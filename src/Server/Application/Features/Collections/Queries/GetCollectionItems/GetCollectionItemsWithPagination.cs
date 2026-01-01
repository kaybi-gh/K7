using System.Linq.Expressions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Common.Models;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Features.Restrictions.Services;
using K7.Server.Domain.Entities.Collections;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Collections.Queries.GetCollectionItems;

public record GetCollectionItemsWithPaginationQuery : IRequest<CollectionItemsPage>
{
    public required Guid CollectionId { get; init; }
    public required int PageNumber { get; init; } = 1;
    public required int PageSize { get; init; } = PagingDefaults.ItemsPageSize;
    public bool IncludeUnavailable { get; init; }
}

/// <summary>
/// One page of a collection. The entries listed in <see cref="ExternalTitles"/> show as the title
/// of the provider: a wished title the server does not have, or one the viewer may not open.
/// Every other entry is its media.
/// </summary>
public sealed class CollectionItemsPage(
    PaginatedList<CollectionItem> page,
    IReadOnlyDictionary<Guid, ExternalTitleDto> externalTitles)
    : PaginatedList<CollectionItem>(page)
{
    public IReadOnlyDictionary<Guid, ExternalTitleDto> ExternalTitles { get; } = externalTitles;

    public ExternalTitleDto? GetExternalTitle(CollectionItem item) => ExternalTitles.GetValueOrDefault(item.Id);
}

public class GetCollectionItemsWithPaginationQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    ExternalTitleStateResolver stateResolver)
    : IRequestHandler<GetCollectionItemsWithPaginationQuery, CollectionItemsPage>
{
    public async Task<CollectionItemsPage> Handle(
        GetCollectionItemsWithPaginationQuery request,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.Id;

        var collection = await context.Collections
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == request.CollectionId && (c.IsPublic || c.UserId == userId), cancellationToken);

        Guard.Against.NotFound(request.CollectionId, collection);

        // Titles outside the catalog are only shown to the owner of a wish collection, the only
        // one who can read it: they mean nothing to a guest or to another server.
        var withTitles = collection.Kind == CollectionKind.Wishes && userId is not null && collection.UserId == userId;

        var query = context.CollectionItems
            .Include(i => i.Media)
                .ThenInclude(m => m!.Pictures)
                    .ThenInclude(p => p.Variants)
            .Include(i => i.Media)
                .ThenInclude(m => m!.IndexedFiles)
            .Include(i => i.Media)
                .ThenInclude(m => m!.PersonRoles)
                    .ThenInclude(r => r.Person)
            .Include(i => i.Media)
                .ThenInclude(m => m!.Ratings)
            .Include(i => (i.Media as MusicAlbum)!.Tracks)
            .Include(i => (i.Media as MusicTrack)!.Album)
                .ThenInclude(a => a!.Pictures)
                    .ThenInclude(p => p.Variants)
            .Include(i => (i.Media as MusicTrack)!.Album)
                .ThenInclude(a => a!.Artist)
            .Include(i => (i.Media as MusicTrack)!.Artist)
            .Include(i => (i.Media as SerieEpisode)!.Season)
            .Include(i => (i.Media as SerieSeason)!.Serie)
                .ThenInclude(s => s!.Pictures)
                    .ThenInclude(p => p.Variants)
            .Where(i => i.CollectionId == request.CollectionId)
            .OrderBy(i => i.Order)
            .AsSplitQuery()
            .AsNoTracking();

        var visible = await BuildVisibleFilterAsync(userId, request.IncludeUnavailable, cancellationToken);
        query = withTitles
            ? query.Where(i => i.ExternalId != null || i.MediaId != null).Where(OrTitle(visible))
            : query.Where(i => i.MediaId != null).Where(visible);

        var page = await query.PaginatedListAsync(request.PageNumber, request.PageSize, cancellationToken);

        var externalTitles = withTitles
            ? await ResolveExternalTitlesAsync(page.Items, visible, userId!.Value, cancellationToken)
            : new Dictionary<Guid, ExternalTitleDto>();

        var medias = page.Items
            .Where(item => item.Media is not null && !externalTitles.ContainsKey(item.Id))
            .Select(item => item.Media!)
            .ToList();

        MediaRatingScope.ScopeToUser(medias, userId);
        if (userId is { } id)
            await UserWatchStateAttacher.AttachAsync(context, medias, id, cancellationToken);

        return new CollectionItemsPage(page, externalTitles);
    }

    /// <summary>
    /// The entries whose media the viewer may see: not hidden, available (or not, on request),
    /// and allowed by the restriction profile of the account.
    /// </summary>
    private async Task<Expression<Func<CollectionItem, bool>>> BuildVisibleFilterAsync(
        Guid? userId, bool includeUnavailable, CancellationToken cancellationToken)
    {
        if (userId is not { } currentUserId)
            return i => true;

        var excludedLibraryIds = context.UserLibraryExclusions
            .Where(e => e.UserId == currentUserId && (e.IsAdminExcluded || e.IsSelfExcluded))
            .Select(e => e.LibraryId);

        var excludedMediaIds = context.UserMediaExclusions
            .Where(e => e.UserId == currentUserId && (e.IsAdminExcluded || e.IsSelfExcluded))
            .Select(e => e.MediaId);

        var availabilities = context.MediaLibraryAvailabilities;

        var restrictionProfile = await context.ContentRestrictionProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Users.Any(u => u.Id == currentUserId), cancellationToken);

        var restrictedMediaIds = restrictionProfile is null
            ? null
            : ContentRestrictionEvaluator.GetRestricted(context.Medias.AsNoTracking(), restrictionProfile).Select(m => m.Id);

        // Series, seasons, albums and artists have no files of their own.
        // Availability is the episode or track linkage, same table the library browse uses.
        Expression<Func<CollectionItem, bool>> filter = includeUnavailable
            ? i => !excludedMediaIds.Contains(i.MediaId!.Value)
                && (!availabilities.Any(a => a.MediaId == i.MediaId)
                    || availabilities.Any(a => a.MediaId == i.MediaId && !excludedLibraryIds.Contains(a.LibraryId)))
            : i => !excludedMediaIds.Contains(i.MediaId!.Value)
                && availabilities.Any(a => a.MediaId == i.MediaId && !excludedLibraryIds.Contains(a.LibraryId));

        if (restrictedMediaIds is null)
            return filter;

        Expression<Func<CollectionItem, bool>> allowed = i => !restrictedMediaIds.Contains(i.MediaId!.Value);
        return And(filter, allowed);
    }

    /// <summary>
    /// For the entries of a wish collection that show as a title: those with no media, and those
    /// whose media the viewer may not see. Each title says what the server knows of it.
    /// </summary>
    private async Task<Dictionary<Guid, ExternalTitleDto>> ResolveExternalTitlesAsync(
        IReadOnlyCollection<CollectionItem> items,
        Expression<Func<CollectionItem, bool>> visible,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var withMedia = items.Where(i => i.MediaId is not null && i.ExternalId is not null).Select(i => i.Id).ToList();
        var visibleIds = withMedia.Count == 0
            ? []
            : (await context.CollectionItems
                .AsNoTracking()
                .Where(i => withMedia.Contains(i.Id))
                .Where(visible)
                .Select(i => i.Id)
                .ToListAsync(cancellationToken))
                .ToHashSet();

        var titles = items
            .Where(i => i.ExternalId is not null && i.ProviderName is not null && i.ExternalMediaType is not null)
            .Where(i => i.MediaId is null || !visibleIds.Contains(i.Id))
            .ToList();

        var result = new Dictionary<Guid, ExternalTitleDto>();
        foreach (var group in titles.GroupBy(i => i.ProviderName!))
        {
            var keys = group.Select(i => new ExternalTitleKey(i.ExternalMediaType!.Value, i.ExternalId!)).ToList();
            var states = await stateResolver.ResolveAsync(group.Key, keys, userId, currentUser.SharedProfileId, cancellationToken);
            foreach (var item in group)
            {
                var title = new ExternalTitle(
                    item.ExternalMediaType!.Value,
                    item.ExternalId!,
                    item.ExternalTitle ?? string.Empty,
                    item.ExternalYear,
                    item.ExternalPosterUrl,
                    null,
                    null,
                    null,
                    Subtitle: item.ExternalSubtitle);
                result[item.Id] = ExternalTitleStateResolver.ToDto(title, states);
            }
        }

        return result;
    }

    private static Expression<Func<CollectionItem, bool>> OrTitle(Expression<Func<CollectionItem, bool>> visible)
    {
        Expression<Func<CollectionItem, bool>> isTitle = i => i.ExternalId != null;
        var parameter = isTitle.Parameters[0];
        var body = Expression.OrElse(isTitle.Body, new ParameterReplacer(visible.Parameters[0], parameter).Visit(visible.Body));
        return Expression.Lambda<Func<CollectionItem, bool>>(body, parameter);
    }

    private static Expression<Func<CollectionItem, bool>> And(
        Expression<Func<CollectionItem, bool>> left, Expression<Func<CollectionItem, bool>> right)
    {
        var parameter = left.Parameters[0];
        var body = Expression.AndAlso(left.Body, new ParameterReplacer(right.Parameters[0], parameter).Visit(right.Body));
        return Expression.Lambda<Func<CollectionItem, bool>>(body, parameter);
    }

    private sealed class ParameterReplacer(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : base.VisitParameter(node);
    }
}
