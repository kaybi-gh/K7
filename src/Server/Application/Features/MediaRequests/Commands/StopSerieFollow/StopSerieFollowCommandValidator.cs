namespace K7.Server.Application.Features.MediaRequests.Commands.StopSerieFollow;

public class StopSerieFollowCommandValidator : AbstractValidator<StopSerieFollowCommand>
{
    public StopSerieFollowCommandValidator()
    {
        RuleFor(x => x.FollowId).NotEmpty();
    }
}
