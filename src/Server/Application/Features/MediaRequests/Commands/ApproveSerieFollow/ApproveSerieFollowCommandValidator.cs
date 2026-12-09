namespace K7.Server.Application.Features.MediaRequests.Commands.ApproveSerieFollow;

public class ApproveSerieFollowCommandValidator : AbstractValidator<ApproveSerieFollowCommand>
{
    public ApproveSerieFollowCommandValidator()
    {
        RuleFor(x => x.FollowId).NotEmpty();
    }
}
