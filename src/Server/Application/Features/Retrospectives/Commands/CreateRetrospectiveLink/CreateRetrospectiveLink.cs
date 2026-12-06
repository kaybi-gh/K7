using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Retrospectives.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Retrospectives;
using K7.Shared.Dtos;

namespace K7.Server.Application.Features.Retrospectives.Commands.CreateRetrospectiveLink;

/// <summary>
/// Makes a public link to the retrospective of the signed-in user over one period.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record CreateRetrospectiveLinkCommand : IRequest<RetrospectiveLinkCreatedDto>
{
    public required DateOnly From { get; init; }
    public required DateOnly To { get; init; }
    public string? TimeZoneId { get; init; }
    public DateTimeOffset? ExpiresAt { get; init; }
}

public class CreateRetrospectiveLinkCommandHandler(
    IApplicationDbContext context,
    IRetrospectivePolicy policy)
    : IRequestHandler<CreateRetrospectiveLinkCommand, RetrospectiveLinkCreatedDto>
{
    public async Task<RetrospectiveLinkCreatedDto> Handle(
        CreateRetrospectiveLinkCommand request,
        CancellationToken cancellationToken)
    {
        var actor = await policy.RequireActorAsync(cancellationToken);
        if (!await policy.ArePublicLinksEnabledAsync(cancellationToken))
            throw new UnprocessableEntityException("Public retrospective links are disabled on this server.");

        var timeZone = string.IsNullOrWhiteSpace(request.TimeZoneId)
            ? await policy.GetTimeZoneAsync(actor.UserId, cancellationToken)
            : RetrospectivePeriod.ResolveTimeZone(request.TimeZoneId);

        var token = ShareTokenHelper.Generate();
        var link = new RetrospectiveLink
        {
            Id = Guid.NewGuid(),
            UserId = actor.UserId,
            TokenHash = ShareTokenHelper.Hash(token),
            PeriodFrom = request.From,
            PeriodTo = request.To,
            TimeZoneId = timeZone.Id,
            ExpiresAt = request.ExpiresAt?.ToUniversalTime()
        };

        context.RetrospectiveLinks.Add(link);
        await context.SaveChangesAsync(cancellationToken);

        return new RetrospectiveLinkCreatedDto { Id = link.Id, Token = token };
    }
}
