using K7.Server.Application.Features.Collections.Services;

namespace K7.Server.Application.Features.Collections.Commands.AddCollectionTitle;

public class AddCollectionTitleCommandValidator : AbstractValidator<AddCollectionTitleCommand>
{
    public AddCollectionTitleCommandValidator()
    {
        RuleFor(x => x.CollectionId).NotEmpty();
        RuleFor(x => x.MediaType).Must(WishCollectionService.IsWishable);
        RuleFor(x => x.ExternalId).NotEmpty().MaximumLength(64);
    }
}
