namespace K7.Server.Application.Features.MediaRequests.Commands.FollowSerie;

public class FollowSerieCommandValidator : AbstractValidator<FollowSerieCommand>
{
    public FollowSerieCommandValidator()
    {
        RuleFor(x => x.ExternalId).NotEmpty().MaximumLength(64);
        RuleFor(x => x.Follow)
            .NotNull()
            .Must(f => f is null || f.FollowUpcomingSeasons || f.FollowWhileWatching)
            .WithMessage("A follow asks for upcoming seasons or for the next season while watching.")
            .Must(f => f is null || !(f.FollowUpcomingSeasons && f.FollowWhileWatching))
            .WithMessage("A follow asks for upcoming seasons or for the next season while watching, not both.");
    }
}
