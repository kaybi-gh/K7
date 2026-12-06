using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Retrospectives.Services;
using K7.Server.Domain.Entities.Retrospectives;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;

namespace K7.Server.Application.Features.Retrospectives.Commands.OpenRetrospectiveLink;

/// <summary>
/// A visitor opens a public retrospective link. Anonymous on purpose. Every way of failing
/// answers the same: a visitor cannot tell a wrong link from a closed one.
/// </summary>
public record OpenRetrospectiveLinkCommand(string Token) : IRequest<RetrospectiveDto>;

public class OpenRetrospectiveLinkCommandHandler(
    IApplicationDbContext context,
    IRetrospectivePolicy policy,
    IRetrospectiveBuilder builder,
    TimeProvider timeProvider)
    : IRequestHandler<OpenRetrospectiveLinkCommand, RetrospectiveDto>
{
    public async Task<RetrospectiveDto> Handle(OpenRetrospectiveLinkCommand request, CancellationToken cancellationToken)
    {
        if (!ShareTokenHelper.LooksValid(request.Token) || !await policy.ArePublicLinksEnabledAsync(cancellationToken))
            throw NotFound();

        var tokenHash = ShareTokenHelper.Hash(request.Token);
        var link = await context.RetrospectiveLinks
            .FirstOrDefaultAsync(l => l.TokenHash == tokenHash, cancellationToken);

        var now = timeProvider.GetUtcNow();
        if (link is null
            || link.GetStatus(now) != RetrospectiveLinkStatus.Active
            || !await policy.HasRetrospectiveAsync(link.UserId, cancellationToken))
            throw NotFound();

        var period = new RetrospectivePeriod(
            link.PeriodFrom,
            link.PeriodTo,
            RetrospectivePeriod.ResolveTimeZone(link.TimeZoneId));
        var dto = await builder.BuildAsync(link.UserId, period, cancellationToken);

        var displayName = await context.Users
            .AsNoTracking()
            .Where(u => u.Id == link.UserId)
            .Select(u => u.DisplayName)
            .FirstOrDefaultAsync(cancellationToken);

        link.AccessCount++;
        link.LastAccessedAt = now;
        await context.SaveChangesAsync(cancellationToken);

        return dto.ForViewer(displayName, keepImages: false);
    }

    private static NotFoundException NotFound() => new("link", nameof(RetrospectiveLink));
}
