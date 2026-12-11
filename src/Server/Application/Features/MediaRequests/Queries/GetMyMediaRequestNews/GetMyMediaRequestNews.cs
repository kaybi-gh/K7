using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Settings;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Queries.GetMyMediaRequestNews;

/// <summary>
/// How many requests of the account were refused, failed or arrived since it last opened
/// "My requests" (<see cref="MediaRequestNews"/>). The requests counted are the ones that list
/// shows: those it made and those it added its voice to, an artist as one line. Nothing is
/// counted while requests are switched off, as nothing is listed.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record GetMyMediaRequestNewsQuery : IRequest<MediaRequestNewsDto>;

public class GetMyMediaRequestNewsQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IDiscoverySettingsService settingsService,
    IUserSettingsService userSettings,
    TimeProvider timeProvider)
    : IRequestHandler<GetMyMediaRequestNewsQuery, MediaRequestNewsDto>
{
    public async Task<MediaRequestNewsDto> Handle(GetMyMediaRequestNewsQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            return new MediaRequestNewsDto();

        if (!(await settingsService.GetAsync(cancellationToken)).RequestsEnabled)
            return new MediaRequestNewsDto();

        var seenAt = await userSettings.GetAsync(userId, UserSettingKeys.MediaRequestsSeenAt, cancellationToken);
        var since = MediaRequestNews.Since(seenAt, timeProvider.GetUtcNow());

        // The dates are compared here: SQLite cannot order DateTimeOffset values in a query.
        var candidates = await context.MediaRequests
            .AsNoTracking()
            .Where(r => (r.UserId == userId || r.Participants.Any(p => p.UserId == userId))
                && r.ParentRequestId == null
                && MediaRequestNews.Statuses.Contains(r.Status))
            .Select(r => new { r.Status, r.DecidedAt, r.AvailableAt, r.LastModified })
            .ToListAsync(cancellationToken);

        var count = candidates.Count(r =>
            MediaRequestNews.IsNews(r.Status, MediaRequestNews.ChangedAt(r.Status, r.DecidedAt, r.AvailableAt, r.LastModified), since));
        return new MediaRequestNewsDto { Count = count };
    }
}
