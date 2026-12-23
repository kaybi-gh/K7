namespace K7.Server.Application.Features.CardPages.Commands.UpdateDefaultCardPageLayout;

public class UpdateDefaultCardPageLayoutCommandValidator : AbstractValidator<UpdateDefaultCardPageLayoutCommand>
{
    public UpdateDefaultCardPageLayoutCommandValidator()
    {
        RuleFor(v => v.Page).IsInEnum();
        RuleFor(v => v.Layout)
            .NotNull()
            .SetValidator(command => new CardPageLayoutValidator(command.Page));
    }
}
