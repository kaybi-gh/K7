using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Common.Models;
using K7.Server.Application.Common.QueryExtensions;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.Recommendations.Services;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Entities.Medias;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.Features.Medias.Queries.GetSimilarMedia;

[Authorize(Roles = $"{Roles.Guest},{Roles.User},{Roles.Administrator}")]
public record GetSimilarMediaQuery : IRequest<List<LiteMediaDto>>
{
    public required Guid MediaId { get; init; }
    public int PageSize { get; init; } = PagingDefaults.DefaultPageSize;
}

public class GetSimilarMediaQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    MediaSimilarityService similarityService)
    : IRequestHandler<GetSimilarMediaQuery, List<LiteMediaDto>>
{
    public async Task<List<LiteMediaDto>> Handle(GetSimilarMediaQuery request, CancellationToken cancellationToken)
    {
        var userId = await currentUser.GetIdAsync(cancellationToken);
        if (userId is null)
            return [];

        var sharedProfileId = await currentUser.GetSharedProfileIdAsync(cancellationToken);
        var mediaIds = await similarityService.GetSimilarMediaIdsAsync(
            request.MediaId, userId.Value, sharedProfileId, Math.Clamp(request.PageSize, 1, PagingDefaults.DefaultPageSize), cancellationToken);

        return await LiteMediaLoader.LoadAsync(context, mediaIds, userId.Value, cancellationToken);
    }
}

/// <summary>Loads cards for titles already picked and checked, keeping their order.</summary>
internal static class LiteMediaLoader
{
    public static async Task<List<LiteMediaDto>> LoadAsync(
        IApplicationDbContext context,
        IReadOnlyList<Guid> mediaIds,
        Guid userId,
        CancellationToken cancellationToken)
    {
        if (mediaIds.Count == 0)
            return [];

        var items = await context.Medias
            .AsNoTracking()
            .Where(m => mediaIds.Contains(m.Id))
            .IncludeMetadataTagsForMapping()
            .Include(m => m.Pictures)
                .ThenInclude(p => p.Variants)
            .Include(m => m.Ratings)
            .Include(m => m.UserMediaStates.Where(s => s.UserId == userId))
            .AsSplitQuery()
            .ToListAsync(cancellationToken);

        MediaRatingScope.ScopeToUser(items, userId);

        var itemsById = items.ToDictionary(m => m.Id);
        return mediaIds
            .Where(itemsById.ContainsKey)
            .Select(id => itemsById[id].ToLiteMediaDto())
            .ToList();
    }
}
