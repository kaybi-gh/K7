namespace K7.Server.Application.Features.Collections.Commands.SetCollectionHidden;

public class SetCollectionHiddenCommandValidator : AbstractValidator<SetCollectionHiddenCommand>
{
    public SetCollectionHiddenCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
    }
}
