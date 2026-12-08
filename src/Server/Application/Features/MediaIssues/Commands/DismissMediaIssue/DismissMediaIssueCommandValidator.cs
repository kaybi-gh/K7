using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaIssues.Commands.DismissMediaIssue;

public class DismissMediaIssueCommandValidator : AbstractValidator<DismissMediaIssueCommand>
{
    public DismissMediaIssueCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.Note).MaximumLength(MediaIssueCatalog.MaxNoteLength);
    }
}
