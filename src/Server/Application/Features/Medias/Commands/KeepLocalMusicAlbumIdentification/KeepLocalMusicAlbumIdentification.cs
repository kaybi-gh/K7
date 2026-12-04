using K7.Server.Application.Common;
using K7.Server.Application.Features.Medias.Services.MusicIdentification;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.Medias.Commands.KeepLocalMusicAlbumIdentification;

/// <summary>
/// Settles an album on its local description (tags and folders): the provider identity of an
/// unconfirmed match is removed, the album leaves the review queue, and no automatic pass
/// searches a provider for it again.
/// </summary>
[Authorize(Roles = Roles.Administrator)]
public record KeepLocalMusicAlbumIdentificationCommand(Guid AlbumId) : IRequest;

public class KeepLocalMusicAlbumIdentificationCommandHandler(IApplicationDbContext context)
    : IRequestHandler<KeepLocalMusicAlbumIdentificationCommand>
{
    public async Task Handle(KeepLocalMusicAlbumIdentificationCommand request, CancellationToken cancellationToken)
    {
        var album = await context.Medias
            .OfType<MusicAlbum>()
            .Include(a => a.ExternalIds)
            .FirstOrDefaultAsync(a => a.Id == request.AlbumId, cancellationToken);

        Guard.Against.NotFound(request.AlbumId, album);

        foreach (var externalId in MusicAlbumProviderIdentity.Remove(album))
            context.ExternalIds.Remove(externalId);

        album.IdentificationSource = MusicIdentificationSource.Local;
        album.IdentificationConfidence = MusicIdentificationConfidence.None;
        album.IdentificationScore = null;
        album.IdentificationReviewReason = null;
        album.IdentificationCandidates = null;

        await context.SaveChangesAsync(cancellationToken);
    }
}
