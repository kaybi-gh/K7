using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Retrospectives.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Settings;
using K7.Shared.Dtos;

namespace K7.Server.Application.Features.Retrospectives.Queries.GetRetrospectiveAvailability;

/// <summary>
/// Tells the client whether to show retrospectives at all, and which years have something to tell.
/// </summary>
[Authorize(Roles = $"{Roles.Guest},{Roles.User},{Roles.Administrator}")]
public record GetRetrospectiveAvailabilityQuery : IRequest<RetrospectiveAvailabilityDto>;

public class GetRetrospectiveAvailabilityQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IRetrospectivePolicy policy,
    IUserSettingsService userSettings)
    : IRequestHandler<GetRetrospectiveAvailabilityQuery, RetrospectiveAvailabilityDto>
{
    public async Task<RetrospectiveAvailabilityDto> Handle(
        GetRetrospectiveAvailabilityQuery request,
        CancellationToken cancellationToken)
    {
        var userId = await currentUser.GetIdAsync(cancellationToken);
        if (userId is not { } id
            || !await policy.IsEnabledAsync(cancellationToken)
            || !await policy.HasRetrospectiveAsync(id, cancellationToken))
            return new RetrospectiveAvailabilityDto();

        // Years are read in UTC here: a play around new year's eve may list a year that turns
        // out empty in the user's time zone, which the page shows as such.
        var years = await context.MediaPlaybackSessions
            .AsNoTracking()
            .Where(s => s.UserId == id && s.CompletedAt != null)
            .Select(s => s.StartedAt.Year)
            .Distinct()
            .ToListAsync(cancellationToken);

        return new RetrospectiveAvailabilityDto
        {
            Enabled = true,
            PublicLinksEnabled = await policy.ArePublicLinksEnabledAsync(cancellationToken),
            Years = years.OrderByDescending(y => y).ToList(),
            TimeZoneId = await userSettings.GetAsync(id, UserSettingKeys.TimeZone, cancellationToken)
        };
    }
}
