namespace K7.Server.Application.Features.CardPages.Commands.UpdateUserCardPageLayout;

public class UpdateUserCardPageLayoutCommandValidator : AbstractValidator<UpdateUserCardPageLayoutCommand>
{
    public UpdateUserCardPageLayoutCommandValidator()
    {
        RuleFor(v => v.Page).IsInEnum();
        RuleFor(v => v.Layout)
            .NotNull()
            .SetValidator(command => new CardPageLayoutValidator(command.Page));
    }
}
