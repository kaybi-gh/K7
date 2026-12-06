using K7.Server.Application.Features.Retrospectives.Services;

namespace K7.Server.Application.Features.Retrospectives.Commands.CreateRetrospectiveLink;

public class CreateRetrospectiveLinkCommandValidator : AbstractValidator<CreateRetrospectiveLinkCommand>
{
    public CreateRetrospectiveLinkCommandValidator(TimeProvider timeProvider)
    {
        RuleFor(x => x.To)
            .GreaterThanOrEqualTo(x => x.From)
            .WithMessage("The period must end after it starts.");

        RuleFor(x => x)
            .Must(x => x.To.DayNumber - x.From.DayNumber < RetrospectivePeriod.MaxDays)
            .WithName(nameof(CreateRetrospectiveLinkCommand.To))
            .WithMessage($"The period covers at most {RetrospectivePeriod.MaxDays} days.");

        RuleFor(x => x.TimeZoneId).MaximumLength(64);

        RuleFor(x => x.ExpiresAt)
            .Must(expiresAt => expiresAt is null || expiresAt > timeProvider.GetUtcNow())
            .WithMessage("The expiry must be in the future.");
    }
}
