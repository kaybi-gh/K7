using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Commands.CreateMediaRequest;

/// <summary>
/// Asks for a title the server does not have. One title has one request at a time: a second
/// user sees who asked instead of asking again. The request is accepted at once when the
/// server approves automatically or when an administrator asks. The notification rules learn
/// which of the two happened.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record CreateMediaRequestCommand(MediaType MediaType, string ExternalId) : IRequest<MediaRequestDto>;

public class CreateMediaRequestCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IDiscoveryAccessService accessService,
    ExternalCatalogService catalog,
    ExternalTitleStateResolver stateResolver,
    MediaRequestQuotaService quotaService,
    MediaRequestProcessor processor,
    MediaRequestEventPublisher events,
    TimeProvider timeProvider)
    : IRequestHandler<CreateMediaRequestCommand, MediaRequestDto>
{
    public const string AlreadyInCatalog = "AlreadyInCatalog";
    public const string AlreadyRequested = "AlreadyRequested";
    public const string QuotaExceeded = "QuotaExceeded";

    public async Task<MediaRequestDto> Handle(CreateMediaRequestCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        var access = await accessService.GetAsync(cancellationToken);
        if (!access.Requests)
            throw new ForbiddenAccessException();

        var details = await catalog.GetDetailsAsync(command.MediaType, command.ExternalId, cancellationToken)
            ?? throw new NotFoundException(command.ExternalId, nameof(ExternalTitle));

        if (!catalog.IsAllowed(details, access.AgeGate))
            throw new ForbiddenAccessException();

        var key = new ExternalTitleKey(command.MediaType, command.ExternalId);
        var states = await stateResolver.ResolveAsync(
            catalog.ProviderName, [key], userId, currentUser.SharedProfileId, cancellationToken);

        if (states.IsInCatalog(key))
            throw new UnprocessableEntityException(AlreadyInCatalog);

        if (states.Requests.TryGetValue(key, out var existing) && existing.IsOpen)
            throw new UnprocessableEntityException(AlreadyRequested);

        if (await quotaService.GetRemainingAsync(userId, command.MediaType, access, cancellationToken) is 0)
            throw new UnprocessableEntityException(QuotaExceeded);

        var request = new MediaRequest
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            MediaType = command.MediaType,
            ProviderName = catalog.ProviderName,
            ExternalId = command.ExternalId,
            Title = details.Title.Title,
            ReleaseYear = details.Title.ReleaseYear,
            PosterUrl = details.Title.PosterUrl,
            Status = MediaRequestStatus.Pending,
            RequestedAt = timeProvider.GetUtcNow()
        };

        if (access.Settings.AutoApproveRequests || access.IsAdministrator)
            await processor.ApproveAsync(request, userId, cancellationToken);

        context.MediaRequests.Add(request);
        await context.SaveChangesAsync(cancellationToken);
        await events.PublishAsync(request, cancellationToken);

        var requesterName = await context.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.DisplayName)
            .FirstOrDefaultAsync(cancellationToken);

        return request.ToDto(requesterName);
    }
}
