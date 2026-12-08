namespace K7.Server.Application.Features.Watchlist.Commands.RemoveWatchlistItem;

public class RemoveWatchlistItemCommandValidator : AbstractValidator<RemoveWatchlistItemCommand>
{
    public RemoveWatchlistItemCommandValidator()
    {
        RuleFor(x => x.ExternalId).NotEmpty().MaximumLength(64);
    }
}
