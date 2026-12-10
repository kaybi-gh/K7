namespace K7.Server.Application.Features.MediaRequests.Commands.JoinMediaRequest;

public class JoinMediaRequestCommandValidator : AbstractValidator<JoinMediaRequestCommand>
{
    public JoinMediaRequestCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
    }
}
