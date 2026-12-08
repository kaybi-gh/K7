namespace K7.Server.Application.Features.MediaIssues.Commands.CancelMediaIssue;

public class CancelMediaIssueCommandValidator : AbstractValidator<CancelMediaIssueCommand>
{
    public CancelMediaIssueCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
    }
}
