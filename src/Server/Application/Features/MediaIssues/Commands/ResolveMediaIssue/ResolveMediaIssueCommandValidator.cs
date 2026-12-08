using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaIssues.Commands.ResolveMediaIssue;

public class ResolveMediaIssueCommandValidator : AbstractValidator<ResolveMediaIssueCommand>
{
    public ResolveMediaIssueCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.Note).MaximumLength(MediaIssueCatalog.MaxNoteLength);
    }
}
