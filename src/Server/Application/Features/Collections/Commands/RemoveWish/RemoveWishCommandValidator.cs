namespace K7.Server.Application.Features.Collections.Commands.RemoveWish;

public class RemoveWishCommandValidator : AbstractValidator<RemoveWishCommand>
{
    public RemoveWishCommandValidator()
    {
        RuleFor(x => x.MediaType).IsInEnum();
        RuleFor(x => x.ExternalId).NotEmpty().MaximumLength(64);
    }
}
