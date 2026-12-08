namespace K7.Server.Application.Features.Collections.Commands.AddMediaWish;

public class AddMediaWishCommandValidator : AbstractValidator<AddMediaWishCommand>
{
    public AddMediaWishCommandValidator()
    {
        RuleFor(x => x.MediaId).NotEmpty();
    }
}
