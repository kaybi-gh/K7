namespace K7.Server.Application.Features.Medias.Commands.KeepLocalMusicAlbumIdentification;

public class KeepLocalMusicAlbumIdentificationCommandValidator
    : AbstractValidator<KeepLocalMusicAlbumIdentificationCommand>
{
    public KeepLocalMusicAlbumIdentificationCommandValidator()
    {
        RuleFor(x => x.AlbumId).NotEmpty();
    }
}
