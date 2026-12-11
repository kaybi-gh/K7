using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Commands.FollowSerie;

/// <summary>
/// Starts the follows of a series without asking for any season, when everything the account
/// would ask for is there already. A kind the series already follows is left to whoever
/// started it; the command is refused with <see cref="MediaRequestErrorCodes.AlreadyRequested"/>
/// when every kind asked is taken. A follow waits for an administrator, unless the server
/// accepts the requests of the account on its own or the account is an administrator.
/// Needs Discover of series, unless the account may open the series in the catalog
/// (<see cref="DiscoveryAccess.CanCompleteSerie"/>).
/// Returns the follows of the series.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record FollowSerieCommand(string ExternalId, SerieFollowRequest Follow)
    : IRequest<IReadOnlyList<SerieFollowDto>>, IChangesAdminRequestQueue;

public class FollowSerieCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IDiscoveryAccessService accessService,
    ExternalCatalogService catalog,
    ExternalTitleStateResolver stateResolver,
    MediaRequestPolicyService policyService,
    SerieFollowService followService,
    MediaRequestGate gate)
    : IRequestHandler<FollowSerieCommand, IReadOnlyList<SerieFollowDto>>
{
    public async Task<IReadOnlyList<SerieFollowDto>> Handle(FollowSerieCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        var access = await accessService.GetAsync(cancellationToken);
        // A series the account may open in the catalog is followed from the catalog: Discover
        // need not be on.
        if (access.StartRefusal(MediaType.Serie) is { } refusal
            && !(access.CanCompleteSerie
                && await stateResolver.IsOpenInCatalogAsync(
                    catalog.GetProviderName(MediaType.Serie),
                    new ExternalTitleKey(MediaType.Serie, command.ExternalId),
                    userId,
                    currentUser.SharedProfileId,
                    cancellationToken)))
            throw new ForbiddenAccessException(refusal);

        var required = MediaRequestRights.FollowsOf(new MediaRequestOptions
        {
            FollowUpcomingSeasons = command.Follow.FollowUpcomingSeasons,
            FollowWhileWatching = command.Follow.FollowWhileWatching
        });
        var rights = await policyService.GetRightsAsync(userId, MediaType.Serie, access, cancellationToken);
        if (required.FirstOrDefault(right => !rights.Contains(right)) is { } missing)
            throw new UnprocessableEntityException(MediaRequestErrorCodes.NotAllowedFor(missing));

        var details = await catalog.GetDetailsAsync(MediaType.Serie, command.ExternalId, cancellationToken)
            ?? throw new NotFoundException(command.ExternalId, nameof(ExternalTitle));

        if (!catalog.IsAllowed(details, access.AgeGate))
            throw new ForbiddenAccessException(MediaRequestErrorCodes.Restricted);

        var providerName = catalog.GetProviderName(MediaType.Serie);
        using (await gate.EnterAsync(cancellationToken))
        {
            var added = await followService.AddAsync(
                userId,
                providerName,
                details.Title,
                SerieFollowService.KindsOf(command.Follow.FollowUpcomingSeasons, command.Follow.FollowWhileWatching),
                request: null,
                active: await policyService.AutoApprovesAsync(userId, MediaType.Serie, access, cancellationToken),
                cancellationToken);
            if (added.Count == 0)
                throw new UnprocessableEntityException(MediaRequestErrorCodes.AlreadyRequested);

            try
            {
                await context.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                // The database keeps one follow of each kind per series: someone got there first.
                context.SerieFollows.RemoveRange(added);
                throw new UnprocessableEntityException(MediaRequestErrorCodes.AlreadyRequested);
            }
        }

        return await followService.ReadAsync(
            providerName, command.ExternalId, userId, currentUser.IsInRole(Roles.Administrator), cancellationToken);
    }
}
