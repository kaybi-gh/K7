using FluentValidation.Results;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Retrospectives.Services;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos;

namespace K7.Server.Application.Features.Retrospectives.Queries.GetMyRetrospective;

/// <summary>
/// The retrospective of the signed-in user. Give a <see cref="Year"/>, or a range with
/// <see cref="From"/> and <see cref="To"/>. Without a time zone, the one the server holds
/// for the user is used.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record GetMyRetrospectiveQuery : IRequest<RetrospectiveDto>
{
    public int? Year { get; init; }
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
    public string? TimeZoneId { get; init; }
}

public class GetMyRetrospectiveQueryHandler(
    IRetrospectivePolicy policy,
    IRetrospectiveBuilder builder,
    TimeProvider timeProvider)
    : IRequestHandler<GetMyRetrospectiveQuery, RetrospectiveDto>
{
    public async Task<RetrospectiveDto> Handle(GetMyRetrospectiveQuery request, CancellationToken cancellationToken)
    {
        var actor = await policy.RequireActorAsync(cancellationToken);

        var timeZone = string.IsNullOrWhiteSpace(request.TimeZoneId)
            ? await policy.GetTimeZoneAsync(actor.UserId, cancellationToken)
            : RetrospectivePeriod.ResolveTimeZone(request.TimeZoneId);

        RetrospectivePeriod period;
        if (request.From is { } from && request.To is { } to)
        {
            period = new RetrospectivePeriod(from, to, timeZone);
        }
        else
        {
            var year = request.Year ?? TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), timeZone).Year;
            if (year is < 1970 or > 9998)
                throw new ValidationException([new ValidationFailure(nameof(request.Year), "The year is out of range.")]);

            period = RetrospectivePeriod.ForYear(year, timeZone);
        }

        if (!period.IsValid)
        {
            throw new ValidationException(
            [
                new ValidationFailure(nameof(request.To), $"The period must end after it starts and cover at most {RetrospectivePeriod.MaxDays} days.")
            ]);
        }

        return await builder.BuildAsync(actor.UserId, period, cancellationToken);
    }
}
