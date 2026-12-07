namespace K7.Server.Application.Features.MediaRequests.Commands.DeclineMediaRequest;

public class DeclineMediaRequestCommandValidator : AbstractValidator<DeclineMediaRequestCommand>
{
    public DeclineMediaRequestCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.Reason).MaximumLength(1000);
    }
}
