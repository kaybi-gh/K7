namespace K7.Server.Application.Features.Collections.Commands.SetDefaultWishCollection;

public class SetDefaultWishCollectionCommandValidator : AbstractValidator<SetDefaultWishCollectionCommand>
{
    public SetDefaultWishCollectionCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
    }
}
