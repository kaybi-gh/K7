namespace K7.Server.Application.Features.MediaIssues.Commands.DeleteMediaIssue;

public class DeleteMediaIssueCommandValidator : AbstractValidator<DeleteMediaIssueCommand>
{
    public DeleteMediaIssueCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
    }
}
