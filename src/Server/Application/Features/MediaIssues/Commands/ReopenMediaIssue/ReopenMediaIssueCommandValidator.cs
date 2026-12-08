namespace K7.Server.Application.Features.MediaIssues.Commands.ReopenMediaIssue;

public class ReopenMediaIssueCommandValidator : AbstractValidator<ReopenMediaIssueCommand>
{
    public ReopenMediaIssueCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
    }
}
