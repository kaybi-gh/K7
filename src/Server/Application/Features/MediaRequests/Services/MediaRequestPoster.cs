using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Helpers;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Events;

namespace K7.Server.Application.Features.MediaRequests.Services;

/// <summary>
/// The poster of a request is kept on the server: the address at the provider (Cover Art Archive,
/// TMDb...) may stop answering long before the request is gone. The copy is downloaded in the
/// background once the request is saved, like the pictures of the catalog; until it is there,
/// and when it could not be fetched, the request shows the address at the provider.
/// </summary>
public static class MediaRequestPoster
{
    /// <summary>The address the request is shown with: its copy once downloaded, else the provider's.</summary>
    public static string? DisplayUrlOf(MediaRequest request) =>
        request.PosterPicture is { LocalPath: not null } picture
            ? $"/api/metadata-pictures/{picture.Id}?size={MetadataPictureSize.Medium}"
            : request.PosterUrl;

    /// <summary>Adds the copy of <see cref="MediaRequest.PosterUrl"/> to a new request, to download once it is saved.</summary>
    public static void Attach(MediaRequest request)
    {
        if (request.PosterPicture is not null
            || !MetadataImageUrlHelper.TryCreateRemoteUri(request.PosterUrl, out var uri)
            || uri is null
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            return;

        var picture = new MetadataPicture
        {
            Type = MetadataPictureType.Poster,
            OriginalRemoteUri = uri,
            MediaRequestId = request.Id,
            MediaRequest = request
        };
        picture.AddDomainEvent(new MetadataPictureCreatedEvent(picture));
        request.PosterPicture = picture;
    }

    /// <summary>
    /// Lets go of the copy of a request that could not be saved, so the next save does not
    /// try it again without its request.
    /// </summary>
    public static void Detach(IApplicationDbContext context, MediaRequest request)
    {
        if (request.PosterPicture is not { } picture)
            return;

        context.MetadataPictures.Remove(picture);
        request.PosterPicture = null;
    }
}
