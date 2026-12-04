namespace K7.Server.Application.Features.Medias.Commands.RestartMusicAlbumIdentification;

public class RestartMusicAlbumIdentificationCommandValidator
    : AbstractValidator<RestartMusicAlbumIdentificationCommand>
{
    public RestartMusicAlbumIdentificationCommandValidator()
    {
        RuleFor(x => x.AlbumId).NotEmpty();
    }
}
