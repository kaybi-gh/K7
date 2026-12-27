namespace K7.Server.Application.Features.Playlists.Commands.SetPlaylistOrder;

public class SetPlaylistOrderCommandValidator : AbstractValidator<SetPlaylistOrderCommand>
{
    public SetPlaylistOrderCommandValidator()
    {
        RuleFor(x => x.PlaylistId).NotEmpty();
        RuleFor(x => x.ItemIds)
            .NotEmpty()
            .Must(ids => ids.Distinct().Count() == ids.Count)
            .WithMessage("An item can only be listed once.");
    }
}
