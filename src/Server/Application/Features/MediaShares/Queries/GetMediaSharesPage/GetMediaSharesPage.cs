using System.Linq.Expressions;
using K7.Server.Application.Common;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Common.Models;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.MediaShares.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Shares;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Requests;
using K7.Shared.Dtos.Shares;

namespace K7.Server.Application.Features.MediaShares.Queries.GetMediaSharesPage;

/// <summary>
/// One page of the shares the current user manages, or of everyone's for an administrator. The client
/// applies the same rules to a server without paging (<c>MediaShareListFilter</c>): change both together.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record GetMediaSharesPageQuery : IRequest<PaginatedList<MediaShareDto>>
{
    /// <summary>Administrators only: list the shares of every user.</summary>
    public bool All { get; init; }

    /// <summary>Only the shares whose root is this media.</summary>
    public Guid? MediaId { get; init; }

    public Guid? CreatorId { get; init; }
    public MediaShareStatus? Status { get; init; }
    public MediaType? MediaType { get; init; }
    public string? Search { get; init; }
    public MediaSharesOrderingOption Sort { get; init; }
    public int PageNumber { get; init; } = 1;
    public int PageSize { get; init; } = PagingDefaults.CompactPageSize;
}

public class GetMediaSharesPageQueryHandler(
    IApplicationDbContext context,
    IIdentityService identityService,
    IMediaShareManager shareManager,
    AccountNameResolver accountNames,
    TimeProvider timeProvider)
    : IRequestHandler<GetMediaSharesPageQuery, PaginatedList<MediaShareDto>>
{
    public async Task<PaginatedList<MediaShareDto>> Handle(GetMediaSharesPageQuery request, CancellationToken cancellationToken)
    {
        var actor = await shareManager.RequireActorAsync(cancellationToken);

        var query = context.MediaShares.AsNoTracking();
        if (!(request.All && actor.IsAdmin))
            query = query.Where(s => s.CreatedByUserId == actor.UserId);

        if (request.MediaId is { } mediaId)
            query = query.Where(s => s.RootMediaId == mediaId);

        if (request.CreatorId is { } creatorId)
            query = query.Where(s => s.CreatedByUserId == creatorId);

        if (request.MediaType is { } mediaType)
            query = query.Where(s => s.RootMedia.Type == mediaType);

        if (request.Status is { } status)
            query = query.Where(await HasStatusAsync(query, status, cancellationToken));

        if (!string.IsNullOrWhiteSpace(request.Search))
            query = await SearchAsync(query, request.Search.Trim(), cancellationToken);

        var page = await Order(query, request.Sort)
            .PaginatedListAsync(request.PageNumber, request.PageSize, cancellationToken);
        var items = await MediaShareDtoBuilder.BuildAsync(
            context, identityService, shareManager, [.. page.Items], cancellationToken);
        return page.WithItems(items);
    }

    // The id settles ties: without it a share could show on two pages, or on none.
    private static IQueryable<MediaShare> Order(IQueryable<MediaShare> query, MediaSharesOrderingOption sort) => sort switch
    {
        MediaSharesOrderingOption.CreatedAsc => query.OrderBy(s => s.Created).ThenBy(s => s.Id),
        MediaSharesOrderingOption.LastAccessedDesc => query
            .OrderBy(s => s.LastAccessedAt == null)
            .ThenByDescending(s => s.LastAccessedAt)
            .ThenByDescending(s => s.Created)
            .ThenByDescending(s => s.Id),
        _ => query.OrderByDescending(s => s.Created).ThenByDescending(s => s.Id)
    };

    /// <summary>
    /// <see cref="MediaShare.GetStatus"/> in SQL. Whether a creator may share is not in the database as
    /// such: the few creators of the list are checked first.
    /// </summary>
    private async Task<Expression<Func<MediaShare, bool>>> HasStatusAsync(
        IQueryable<MediaShare> shares, MediaShareStatus status, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        switch (status)
        {
            case MediaShareStatus.Revoked:
                return s => s.RevokedAt != null;
            case MediaShareStatus.Expired:
                return s => s.RevokedAt == null && s.ExpiresAt != null && s.ExpiresAt <= now;
            case MediaShareStatus.Consumed:
                return s => s.RevokedAt == null && (s.ExpiresAt == null || s.ExpiresAt > now) && s.ConsumedAt != null;
            case MediaShareStatus.Exhausted:
                return s => s.RevokedAt == null && (s.ExpiresAt == null || s.ExpiresAt > now) && s.ConsumedAt == null
                    && s.MaxAccessCount != null && s.AccessCount >= s.MaxAccessCount;
        }

        var suspendedCreators = new List<Guid>();
        foreach (var creatorId in await shares.Select(s => s.CreatedByUserId).Distinct().ToListAsync(cancellationToken))
        {
            if (!await shareManager.CanUserShareAsync(creatorId, cancellationToken))
                suspendedCreators.Add(creatorId);
        }

        var suspended = status == MediaShareStatus.Suspended;
        return s => s.RevokedAt == null && (s.ExpiresAt == null || s.ExpiresAt > now) && s.ConsumedAt == null
            && (s.MaxAccessCount == null || s.AccessCount < s.MaxAccessCount)
            && suspendedCreators.Contains(s.CreatedByUserId) == suspended;
    }

    /// <summary>The label, the media or what holds it (series, album, artist), or the creator.</summary>
    private async Task<IQueryable<MediaShare>> SearchAsync(
        IQueryable<MediaShare> query, string search, CancellationToken cancellationToken)
    {
        var creators = await accountNames.SearchAsync(
            context.Users.Where(u => context.MediaShares.Any(s => s.CreatedByUserId == u.Id)), search, cancellationToken);
        var term = search.ToLowerInvariant();
        return query.Where(s =>
            (s.Label != null && s.Label.ToLower().Contains(term))
            || (s.RootMedia.Title != null && s.RootMedia.Title.ToLower().Contains(term))
            || context.Medias.OfType<SerieEpisode>().Any(e =>
                e.Id == s.RootMediaId && e.Serie.Title != null && e.Serie.Title.ToLower().Contains(term))
            || context.Medias.OfType<SerieSeason>().Any(e =>
                e.Id == s.RootMediaId && e.Serie.Title != null && e.Serie.Title.ToLower().Contains(term))
            || context.Medias.OfType<MusicTrack>().Any(t =>
                t.Id == s.RootMediaId && t.Album.Title != null && t.Album.Title.ToLower().Contains(term))
            || context.Medias.OfType<MusicAlbum>().Any(a =>
                a.Id == s.RootMediaId && a.Artist != null && a.Artist.Title != null && a.Artist.Title.ToLower().Contains(term))
            || creators.Contains(s.CreatedByUserId));
    }
}
