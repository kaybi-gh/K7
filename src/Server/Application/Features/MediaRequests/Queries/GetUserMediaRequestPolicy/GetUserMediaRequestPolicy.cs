using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Queries.GetUserMediaRequestPolicy;

/// <summary>
/// What the sheet of an account in the admin shows about its requests: whether requests are
/// on, how many the account made, whether problem reports are on and how many it sent, the
/// quotas and rights an administrator set for it, with the values of the server they replace,
/// and the kinds of Discover the server suggests, among which the account sees some or all.
/// </summary>
[Authorize(Roles = Roles.Administrator)]
public record GetUserMediaRequestPolicyQuery(Guid UserId) : IRequest<AdminUserMediaRequestsDto>;

public class GetUserMediaRequestPolicyQueryHandler(
    IApplicationDbContext context,
    IDiscoverySettingsService settingsService,
    MediaRequestPolicyService policyService)
    : IRequestHandler<GetUserMediaRequestPolicyQuery, AdminUserMediaRequestsDto>
{
    public async Task<AdminUserMediaRequestsDto> Handle(GetUserMediaRequestPolicyQuery request, CancellationToken cancellationToken)
    {
        if (!await context.Users.AsNoTracking().AnyAsync(u => u.Id == request.UserId, cancellationToken))
            throw new NotFoundException(request.UserId.ToString(), "User");

        var settings = await settingsService.GetAsync(cancellationToken);

        // The albums an artist brought are part of its request: they do not count apart.
        var requestCount = await context.MediaRequests
            .AsNoTracking()
            .CountAsync(r => r.UserId == request.UserId && r.ParentRequestId == null, cancellationToken);

        var issueCount = await context.MediaIssues
            .AsNoTracking()
            .CountAsync(i => i.UserId == request.UserId, cancellationToken);

        return new AdminUserMediaRequestsDto
        {
            RequestsEnabled = settings.RequestsEnabled,
            RequestCount = requestCount,
            IssuesEnabled = settings.IssuesEnabled,
            IssueCount = issueCount,
            Policy = await policyService.GetAsync(request.UserId, cancellationToken),
            SuggestedDiscoverRights = settings.SuggestedDiscoverRights(),
            DiscoverEnabled = settings.DiscoverEnabled,
            ServerQuotas = new Dictionary<string, MediaRequestQuotaDto>
            {
                [MediaRequestQuotaKinds.Movie] = settings.Quota(MediaType.Movie),
                [MediaRequestQuotaKinds.Serie] = settings.Quota(MediaType.Serie),
                [MediaRequestQuotaKinds.Album] = settings.Quota(MediaType.MusicAlbum),
                [MediaRequestQuotaKinds.Artist] = settings.Quota(MediaType.MusicArtist)
            },
            DefaultRights = settings.DefaultRequestRights with
            {
                Movies = MediaRequestRights.Normalize(settings.DefaultRequestRights.Movies, MediaRequestRights.Movies),
                Music = MediaRequestRights.Normalize(settings.DefaultRequestRights.Music, MediaRequestRights.Music),
                AutoApproval = settings.DefaultAutoApproval()
            }
        };
    }
}
