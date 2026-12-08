namespace K7.Server.Application.Features.MediaRequests.Commands.ApproveMediaRequest;

public class ApproveMediaRequestCommandValidator : AbstractValidator<ApproveMediaRequestCommand>
{
    public ApproveMediaRequestCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
    }
}
