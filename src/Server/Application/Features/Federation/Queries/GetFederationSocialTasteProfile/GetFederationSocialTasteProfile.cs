using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Features.Federation.Services;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;

namespace K7.Server.Application.Features.Federation.Queries.GetFederationSocialTasteProfile;

public record GetFederationSocialTasteProfileQuery(string? ClientId, string? ViewerAssertion, Guid OriginUserId)
    : IRequest<TasteProfileDto>;

/// <summary>
/// Gives the taste profile of a local user to a user of a peer server. Empty unless the server
/// policy sends taste profiles out and the owner shares theirs with that viewer.
/// </summary>
public class GetFederationSocialTasteProfileQueryHandler(
    IPeerAuthorizationService peerAuthorization,
    IApplicationDbContext context,
    IUserFederationPrivacyService privacyService,
    IContentVisibilityEvaluator visibilityEvaluator,
    ITasteProfileService tasteProfileService)
    : IRequestHandler<GetFederationSocialTasteProfileQuery, TasteProfileDto>
{
    public async Task<TasteProfileDto> Handle(
        GetFederationSocialTasteProfileQuery request,
        CancellationToken cancellationToken)
    {
        var resolved = await peerAuthorization.ResolvePeerWithViewerAsync(
            request.ClientId, request.ViewerAssertion, cancellationToken);
        var (peer, viewer) = resolved!.Value;

        if (!await visibilityEvaluator.IsFederationSocialEnabledAsync(
                FederationContentType.TasteProfile, outbound: true, peer.Id, cancellationToken))
            return new TasteProfileDto();

        var owner = await context.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == request.OriginUserId && u.PeerServerId == null, cancellationToken);

        if (owner is null)
            throw new NotFoundException(request.OriginUserId.ToString(), "User");

        var privacy = await privacyService.GetPrivacyAsync(owner.Id, cancellationToken);
        if (!await visibilityEvaluator.CanViewFederatedAsync(
                viewer.OriginUserId,
                peer.Id,
                owner.Id,
                FederationContentType.TasteProfile,
                privacy.Share.TasteProfile,
                cancellationToken: cancellationToken))
            return new TasteProfileDto();

        var profile = await tasteProfileService.GetAsync(owner.Id, cancellationToken);
        return profile.ToDto(TasteProfileMappings.ProfilePageMaxPerKind, includeEntityIds: false);
    }
}
