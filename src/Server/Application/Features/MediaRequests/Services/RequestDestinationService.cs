using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.MediaRequests.Services;

/// <summary>
/// The libraries requests go to (<see cref="LibraryRequestDestination"/>): which one a request
/// is sent to, and which ones an account may choose from.
/// </summary>
public sealed class RequestDestinationService(IApplicationDbContext context)
{
    /// <summary>The type of library a kind of title goes to. Null for a kind that cannot be asked for.</summary>
    public static LibraryMediaType? LibraryTypeOf(MediaType mediaType) => mediaType switch
    {
        MediaType.Movie => LibraryMediaType.Movie,
        MediaType.Serie => LibraryMediaType.Serie,
        MediaType.MusicAlbum or MediaType.MusicArtist => LibraryMediaType.Music,
        _ => null
    };

    /// <summary>The default destination of the type of <paramref name="mediaType"/>. Null when the type has none.</summary>
    public async Task<LibraryRequestDestination?> GetDefaultAsync(MediaType mediaType, CancellationToken cancellationToken = default)
    {
        if (LibraryTypeOf(mediaType) is not { } libraryType)
            return null;

        return await context.LibraryRequestDestinations
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.MediaType == libraryType && d.IsDefault, cancellationToken);
    }

    /// <summary>
    /// Gives a request the library and the profile of <paramref name="destination"/>, the
    /// default one of its type when null. A request whose type has no destination keeps none:
    /// it is handled by hand, as when no service is set up.
    /// </summary>
    public async Task ApplyAsync(
        MediaRequest request,
        LibraryRequestDestination? destination = null,
        int? qualityProfileId = null,
        string? qualityProfileName = null,
        CancellationToken cancellationToken = default)
    {
        destination ??= await GetDefaultAsync(request.MediaType, cancellationToken);
        if (destination is null)
        {
            request.DestinationLibraryId = null;
            request.QualityProfileId = null;
            request.QualityProfileName = null;
            return;
        }

        request.DestinationLibraryId = destination.LibraryId;
        request.QualityProfileId = qualityProfileId ?? destination.QualityProfileId;
        request.QualityProfileName = qualityProfileId is null ? destination.QualityProfileName : qualityProfileName;
    }

    /// <summary>
    /// Gives each type that has destinations and lost its default one (its service removed)
    /// a default again: the oldest destination left.
    /// </summary>
    public async Task RepairAsync(CancellationToken cancellationToken = default)
    {
        var all = await context.LibraryRequestDestinations.ToListAsync(cancellationToken);
        var promoted = false;
        foreach (var type in all.GroupBy(d => d.MediaType).Where(g => !g.Any(d => d.IsDefault)))
        {
            type.OrderBy(d => d.Created).First().IsDefault = true;
            promoted = true;
        }

        if (promoted)
            await context.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Gives a request what another one goes to: an album its artist, a season its follow.</summary>
    public static void Inherit(MediaRequest request, MediaRequest from)
    {
        request.DestinationLibraryId = from.DestinationLibraryId;
        request.QualityProfileId = from.QualityProfileId;
        request.QualityProfileName = from.QualityProfileName;
    }
}
