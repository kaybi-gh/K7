namespace K7.Server.Application.Features.Collections.Commands.RemoveMediaWish;

public class RemoveMediaWishCommandValidator : AbstractValidator<RemoveMediaWishCommand>
{
    public RemoveMediaWishCommandValidator()
    {
        RuleFor(x => x.MediaId).NotEmpty();
    }
}
