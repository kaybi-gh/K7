using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.MediaIssues.Services;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaIssues.Queries.GetMyMediaIssues;

/// <summary>
/// The problems the signed-in account reported, latest first. They stay listed after the
/// administrator turns the reports off.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record GetMyMediaIssuesQuery : IRequest<IReadOnlyList<MediaIssueDto>>;

public class GetMyMediaIssuesQueryHandler(IUser currentUser, MediaIssueReader reader)
    : IRequestHandler<GetMyMediaIssuesQuery, IReadOnlyList<MediaIssueDto>>
{
    public async Task<IReadOnlyList<MediaIssueDto>> Handle(GetMyMediaIssuesQuery request, CancellationToken cancellationToken) =>
        currentUser.Id is { } userId
            ? await reader.ListAsync(userId, cancellationToken)
            : [];
}
