namespace K7.Server.Application.Features.Diagnostics.Commands.IgnoreDiagnosticItems;

public class IgnoreDiagnosticItemsCommandValidator : AbstractValidator<IgnoreDiagnosticItemsCommand>
{
    public IgnoreDiagnosticItemsCommandValidator()
    {
        RuleFor(x => x.Issue).IsInEnum();
        RuleFor(x => x.EntityIds).NotEmpty().When(x => x.EntityIds is not null);
    }
}
