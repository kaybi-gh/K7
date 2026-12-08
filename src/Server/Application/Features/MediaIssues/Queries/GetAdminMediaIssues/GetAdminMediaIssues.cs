using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.MediaIssues.Services;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaIssues.Queries.GetAdminMediaIssues;

/// <summary>
/// Every problem reported on the server, latest first (<see cref="MediaIssueReader.MaxIssues"/>
/// at most). The queue of the requests reads the same list.
/// </summary>
[Authorize(Roles = Roles.Administrator)]
public record GetAdminMediaIssuesQuery : IRequest<IReadOnlyList<MediaIssueDto>>;

public class GetAdminMediaIssuesQueryHandler(MediaIssueReader reader)
    : IRequestHandler<GetAdminMediaIssuesQuery, IReadOnlyList<MediaIssueDto>>
{
    public async Task<IReadOnlyList<MediaIssueDto>> Handle(GetAdminMediaIssuesQuery request, CancellationToken cancellationToken) =>
        await reader.ListAsync(userId: null, cancellationToken);
}
