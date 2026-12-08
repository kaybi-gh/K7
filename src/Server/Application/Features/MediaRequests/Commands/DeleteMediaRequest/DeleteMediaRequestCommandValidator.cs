namespace K7.Server.Application.Features.MediaRequests.Commands.DeleteMediaRequest;

public class DeleteMediaRequestCommandValidator : AbstractValidator<DeleteMediaRequestCommand>
{
    public DeleteMediaRequestCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
    }
}
