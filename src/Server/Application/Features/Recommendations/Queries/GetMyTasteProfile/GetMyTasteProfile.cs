using K7.Server.Application.Common.Interfaces;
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
        var maxPerKind = Math.Clamp(request.MaxPerKind, 1, MaxPerKindLimit);

        // Only what the user likes is shown: dislikes steer recommendations but are not a profile.
        var affinities = profile.Affinities
            .Where(a => a.Weight > 0)
            .GroupBy(a => a.Kind)
            .OrderBy(g => g.Key)
            .SelectMany(g =>
            {
                var strongest = g.Max(a => a.Weight);
                return g
                    .OrderByDescending(a => a.Weight)
                    .Take(maxPerKind)
                    .Select(a => new TasteAffinityDto
                    {
                        Kind = a.Kind,
                        EntityId = a.EntityId,
                        DisplayName = a.DisplayName,
                        Score = Math.Round(a.Weight / strongest, 3),
                        ItemCount = a.ItemCount
                    });
            })
            .ToList();

        return new TasteProfileDto
        {
            GeneratedAt = profile.GeneratedAt,
            SampleSize = profile.SampleSize,
            Affinities = affinities
        };
    }
}
