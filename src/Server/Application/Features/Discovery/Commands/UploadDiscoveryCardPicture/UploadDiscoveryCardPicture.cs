using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.MetadataPictures.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.Discovery.Commands.UploadDiscoveryCardPicture;

/// <summary>Imports a picture for the Discover card. The card takes it once it is saved with its id.</summary>
[Authorize(Roles = Roles.Administrator)]
public record UploadDiscoveryCardPictureCommand(Stream FileStream, string FileName) : IRequest<Guid>;

public class UploadDiscoveryCardPictureCommandHandler(IApplicationDbContext context, ICoverPictureUploadService coverUpload)
    : IRequestHandler<UploadDiscoveryCardPictureCommand, Guid>
{
    public async Task<Guid> Handle(UploadDiscoveryCardPictureCommand request, CancellationToken cancellationToken)
    {
        var id = Guid.NewGuid();
        context.MetadataPictures.Add(new MetadataPicture
        {
            Id = id,
            Type = MetadataPictureType.Cover,
            LocalPath = await coverUpload.SaveUploadedCoverAsync(
                request.FileStream, request.FileName, DiscoveryCardPictures.Folder, id, cancellationToken)
        });
        await context.SaveChangesAsync(cancellationToken);

        await coverUpload.EnqueueVariantGenerationAsync(id, cancellationToken);
        return id;
    }
}

/// <summary>An imported picture belongs to no title nor account: its folder, named after its id, tells it apart.</summary>
internal static class DiscoveryCardPictures
{
    public const string Folder = "discovery-card";

    public static bool IsUpload(MetadataPicture picture) =>
        picture.LocalPath?.Replace('\\', '/').Contains($"{Folder}/{picture.Id}/", StringComparison.OrdinalIgnoreCase) == true;
}
