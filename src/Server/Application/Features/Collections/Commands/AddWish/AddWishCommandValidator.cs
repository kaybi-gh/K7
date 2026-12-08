using K7.Server.Application.Features.Collections.Services;

namespace K7.Server.Application.Features.Collections.Commands.AddWish;

public class AddWishCommandValidator : AbstractValidator<AddWishCommand>
{
    public AddWishCommandValidator()
    {
        RuleFor(x => x.MediaType).Must(WishCollectionService.IsWishable);
        RuleFor(x => x.ExternalId).NotEmpty().MaximumLength(64);
    }
}
