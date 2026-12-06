using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Models;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Medias.Queries.GetSimilarMedia;
using K7.Server.Application.Features.Recommendations.Services;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Entities.Medias;

namespace K7.Server.Application.Features.Medias.Queries.GetMediaSuggestions;

[Authorize(Roles = $"{Roles.Guest},{Roles.User},{Roles.Administrator}")]
public record GetMediaSuggestionsQuery : IRequest<MediaSuggestionsDto>
{
    public required Guid MediaId { get; init; }

    /// <summary>False when the page does not show the row: it is then not computed.</summary>
    public bool IncludeSimilar { get; init; } = true;

    public bool IncludeSamePerson { get; init; } = true;

    public int PageSize { get; init; } = PagingDefaults.DefaultPageSize;
}

public class GetMediaSuggestionsQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    MediaSimilarityService similarityService)
    : IRequestHandler<GetMediaSuggestionsQuery, MediaSuggestionsDto>
{
    public async Task<MediaSuggestionsDto> Handle(GetMediaSuggestionsQuery request, CancellationToken cancellationToken)
    {
        var userId = await currentUser.GetIdAsync(cancellationToken);
        if (userId is null)
            return new MediaSuggestionsDto();

        var sharedProfileId = await currentUser.GetSharedProfileIdAsync(cancellationToken);
        var pageSize = Math.Clamp(request.PageSize, 1, PagingDefaults.DefaultPageSize);

        List<LiteMediaDto> similar = [];
        if (request.IncludeSimilar)
        {
            var similarIds = await similarityService.GetSimilarMediaIdsAsync(
                request.MediaId, userId.Value, sharedProfileId, pageSize, cancellationToken);
            similar = await LiteMediaLoader.LoadAsync(context, similarIds, userId.Value, cancellationToken);
        }

        MediaSamePersonDto? samePerson = null;
        if (request.IncludeSamePerson)
        {
            var titles = await similarityService.GetSamePersonTitlesAsync(
                request.MediaId, userId.Value, sharedProfileId, pageSize, cancellationToken);
            if (titles is not null)
            {
                samePerson = new MediaSamePersonDto
                {
                    PersonId = titles.PersonId,
                    PersonName = titles.PersonName,
                    Items = await LiteMediaLoader.LoadAsync(context, titles.MediaIds, userId.Value, cancellationToken)
                };
            }
        }

        return new MediaSuggestionsDto { Similar = similar, SamePerson = samePerson };
    }
}
