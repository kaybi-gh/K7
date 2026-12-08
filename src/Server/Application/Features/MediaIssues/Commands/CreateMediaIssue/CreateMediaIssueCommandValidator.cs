using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaIssues.Commands.CreateMediaIssue;

/// <summary>
/// What can be checked without the media: a known category and problem, a bounded comment, one
/// written for "something else", and a track that is a real index. Whether they fit the kind of
/// media is checked by the handler, once the media is read.
/// </summary>
public class CreateMediaIssueCommandValidator : AbstractValidator<CreateMediaIssueCommand>
{
    public CreateMediaIssueCommandValidator()
    {
        RuleFor(x => x.MediaId).NotEmpty();
        RuleFor(x => x.Category).NotEmpty().MaximumLength(32)
            .Must(category => MediaIssueCatalog.ReportableTypes.Any(type => MediaIssueCatalog.CategoriesFor(type).Contains(category)))
            .WithMessage("Unknown category.");
        RuleFor(x => x.Problem).NotEmpty().MaximumLength(64)
            .Must((command, problem) => MediaIssueCatalog.ReportableTypes.Any(type => MediaIssueCatalog.IsAllowed(type, command.Category, problem)))
            .WithMessage("Unknown problem for this category.");
        RuleFor(x => x.Comment).MaximumLength(MediaIssueCatalog.MaxCommentLength);
        RuleFor(x => x.Comment)
            .Must(comment => !string.IsNullOrWhiteSpace(comment))
            .When(x => MediaIssueCatalog.RequiresComment(x.Problem))
            .WithMessage("Say what the problem is.");
        RuleFor(x => x.TrackIndex).GreaterThanOrEqualTo(0).When(x => x.TrackIndex is not null);
        RuleFor(x => x.TrackLabel).MaximumLength(MediaIssueCatalog.MaxTrackLabelLength);
    }
}
