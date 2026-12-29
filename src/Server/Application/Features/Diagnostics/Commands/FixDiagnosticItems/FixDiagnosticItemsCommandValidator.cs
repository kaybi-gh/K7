using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.Diagnostics.Commands.FixDiagnosticItems;

public class FixDiagnosticItemsCommandValidator : AbstractValidator<FixDiagnosticItemsCommand>
{
    public FixDiagnosticItemsCommandValidator()
    {
        RuleFor(x => x.EntityIds).NotNull();
        RuleForEach(x => x.EntityIds).NotEmpty();
        RuleFor(x => x.Action).IsInEnum();
        RuleFor(x => x.KeepEntityId)
            .Must((command, id) => command.Action == DiagnosticFixAction.MergeDuplicateExternalIds
                && command.EntityIds.Contains(id!.Value))
            .When(x => x.KeepEntityId is not null && x.EntityIds is not null)
            .WithMessage("The entry to keep must be one of the duplicates to merge.");
    }
}
