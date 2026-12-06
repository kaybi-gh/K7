using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Federation.Services;
using K7.Server.Application.Features.Retrospectives.Services;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;

namespace K7.Server.Application.Features.Federation.Queries.GetFederationSocialRetrospective;

public record GetFederationSocialRetrospectiveQuery(string? ClientId, string? ViewerAssertion, Guid OriginUserId)
    : IRequest<RetrospectiveDto>;

/// <summary>
/// Gives the latest retrospective of a local user to a user of a peer server. Empty unless the
/// server policy sends retrospectives out and the owner shares theirs with that viewer.
/// </summary>
public class GetFederationSocialRetrospectiveQueryHandler(
    IPeerAuthorizationService peerAuthorization,
    IApplicationDbContext context,
    IUserFederationPrivacyService privacyService,
    IContentVisibilityEvaluator visibilityEvaluator,
    ISharedRetrospectiveProvider sharedRetrospectives)
    : IRequestHandler<GetFederationSocialRetrospectiveQuery, RetrospectiveDto>
{
    public async Task<RetrospectiveDto> Handle(
        GetFederationSocialRetrospectiveQuery request,
        CancellationToken cancellationToken)
    {
        var resolved = await peerAuthorization.ResolvePeerWithViewerAsync(
            request.ClientId, request.ViewerAssertion, cancellationToken);
        var (peer, viewer) = resolved!.Value;

        if (!await visibilityEvaluator.IsFederationSocialEnabledAsync(
                FederationContentType.Retrospective, outbound: true, peer.Id, cancellationToken))
            return new RetrospectiveDto();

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
                FederationContentType.Retrospective,
                privacy.Share.Retrospective,
                cancellationToken: cancellationToken))
            return new RetrospectiveDto();

        // Pictures and ids only mean something on this server.
        return await sharedRetrospectives.GetLatestAsync(owner.Id, keepImages: false, cancellationToken)
            ?? new RetrospectiveDto();
    }
}
