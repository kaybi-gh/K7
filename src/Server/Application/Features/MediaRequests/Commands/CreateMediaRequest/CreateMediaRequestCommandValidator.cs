using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Commands.CreateMediaRequest;

public class CreateMediaRequestCommandValidator : AbstractValidator<CreateMediaRequestCommand>
{
    public CreateMediaRequestCommandValidator()
    {
        RuleFor(x => x.MediaType)
            .Must(t => t is MediaType.Movie or MediaType.Serie or MediaType.MusicAlbum or MediaType.MusicArtist);
        RuleFor(x => x.Options!.ReleaseKinds)
            .Must(kinds => kinds is null || kinds.Count <= MusicReleaseKinds.Requestable.Count)
            .When(x => x.Options is not null);
        RuleFor(x => x.ExternalId).NotEmpty().MaximumLength(64);
    }
}
