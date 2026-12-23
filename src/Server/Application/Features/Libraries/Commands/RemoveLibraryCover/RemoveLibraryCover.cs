using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.MetadataPictures.Services;
using K7.Server.Domain.Constants;

namespace K7.Server.Application.Features.Libraries.Commands.RemoveLibraryCover;

[Authorize(Roles = Roles.Administrator)]
public record RemoveLibraryCoverCommand(Guid LibraryGroupId) : IRequest;

public class RemoveLibraryCoverCommandHandler(
    IApplicationDbContext context,
    ICoverPictureUploadService coverUpload)
    : IRequestHandler<RemoveLibraryCoverCommand>
{
    public async Task Handle(RemoveLibraryCoverCommand request, CancellationToken cancellationToken)
    {
        var libraryGroup = await context.LibraryGroups
            .Include(g => g.CoverPicture)
                .ThenInclude(p => p!.Variants)
            .FirstOrDefaultAsync(g => g.Id == request.LibraryGroupId, cancellationToken);

        Guard.Against.NotFound(request.LibraryGroupId, libraryGroup);

        if (libraryGroup.CoverPicture is null)
            return;

        coverUpload.RemoveExistingCover(libraryGroup.CoverPicture, "library-groups", libraryGroup.Id);
        await context.SaveChangesAsync(cancellationToken);
    }
}
