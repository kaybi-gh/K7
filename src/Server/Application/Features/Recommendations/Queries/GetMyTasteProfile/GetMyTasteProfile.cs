using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Common.Security;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos;

namespace K7.Server.Application.Features.Recommendations.Queries.GetMyTasteProfile;

[Authorize(Roles = $"{Roles.Guest},{Roles.User},{Roles.Administrator}")]
public record GetMyTasteProfileQuery : IRequest<TasteProfileDto>
{
    /// <summary>Most affinities returned for each kind (genre, person...).</summary>
    public int MaxPerKind { get; init; } = 10;
}

public class GetMyTasteProfileQueryHandler(ITasteProfileService tasteProfileService, IUser currentUser)
    : IRequestHandler<GetMyTasteProfileQuery, TasteProfileDto>
{
    private const int MaxPerKindLimit = 50;

    public async Task<TasteProfileDto> Handle(GetMyTasteProfileQuery request, CancellationToken cancellationToken)
    {
        var userId = await currentUser.GetIdAsync(cancellationToken);
        if (userId is null)
            return new TasteProfileDto();

        var profile = await tasteProfileService.GetAsync(userId.Value, cancellationToken);
        return profile.ToDto(Math.Clamp(request.MaxPerKind, 1, MaxPerKindLimit));
    }
}
