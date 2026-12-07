using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.Watchlist.Commands.AddWatchlistItem;

public class AddWatchlistItemCommandValidator : AbstractValidator<AddWatchlistItemCommand>
{
    public AddWatchlistItemCommandValidator()
    {
        RuleFor(x => x.MediaType)
            .Must(t => t is MediaType.Movie or MediaType.Serie or MediaType.MusicAlbum or MediaType.MusicArtist);
        RuleFor(x => x.ExternalId).NotEmpty().MaximumLength(64);
    }
}
