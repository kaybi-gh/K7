using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Features.MediaRequests.Services.Arr;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Services;

/// <summary>
/// The libraries requests go to (<see cref="LibraryRequestDestination"/>): which one a request
/// is sent to, and which ones an account may choose from.
/// </summary>
public sealed class RequestDestinationService(IApplicationDbContext context, ArrOptionsReader options)
{
    /// <summary>The type of library a kind of title goes to. Null for a kind that cannot be asked for.</summary>
    public static LibraryMediaType? LibraryTypeOf(MediaType mediaType) => LibraryDestinationRules.LibraryTypeOf(mediaType);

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

    /// <summary>The library is hidden from the account, by an administrator or by the account itself.</summary>
    public Task<bool> IsHiddenFromAsync(Guid userId, Guid libraryId, CancellationToken cancellationToken = default) =>
        context.UserLibraryExclusions
            .AsNoTracking()
            .AnyAsync(e => e.UserId == userId && e.LibraryId == libraryId && (e.IsAdminExcluded || e.IsSelfExcluded), cancellationToken);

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

    /// <summary>
    /// The libraries <paramref name="userId"/> may send a title to: the linked libraries of its
    /// type, the ones hidden from the account left out, the default first. A series of the
    /// catalog, or an album or an artist whose artist the server has, goes to the library that
    /// holds it when that library is linked: it is the only one, with the reason (blocked when
    /// that library is hidden from the account).
    /// </summary>
    /// <param name="artistExternalId">For an album: its artist at the provider.</param>
    public async Task<RequestDestinationChoice> GetChoiceAsync(
        Guid userId,
        MediaType mediaType,
        string providerName,
        string externalId,
        string? artistExternalId = null,
        CancellationToken cancellationToken = default)
    {
        if (LibraryTypeOf(mediaType) is not { } libraryType)
            return RequestDestinationChoice.None;

        var linked = await context.LibraryRequestDestinations
            .AsNoTracking()
            .Where(d => d.MediaType == libraryType && d.Library!.PeerServerId == null)
            .Select(d => new { d.LibraryId, d.Library!.Title, d.IsDefault })
            .ToListAsync(cancellationToken);
        if (linked.Count == 0)
            return RequestDestinationChoice.None;

        var hidden = await context.UserLibraryExclusions
            .AsNoTracking()
            .Where(e => e.UserId == userId && (e.IsAdminExcluded || e.IsSelfExcluded))
            .Select(e => e.LibraryId)
            .ToListAsync(cancellationToken);

        // The title belongs to a library already. When that library is hidden from the account,
        // the account may not send anything there, nor read its name.
        var (lockedId, reason) = await FindHomeAsync(mediaType, providerName, externalId, artistExternalId, cancellationToken);
        if (lockedId is { } id && linked.FirstOrDefault(l => l.LibraryId == id) is { } home)
        {
            return hidden.Contains(home.LibraryId)
                ? new RequestDestinationChoice([], Blocked: true)
                : new RequestDestinationChoice([new RequestDestinationDto { LibraryId = home.LibraryId, Title = home.Title, IsDefault = home.IsDefault, LockedReason = reason }]);
        }
        var offered = linked
            .Where(l => !hidden.Contains(l.LibraryId))
            .OrderByDescending(l => l.IsDefault)
            .ThenBy(l => l.Title, StringComparer.CurrentCultureIgnoreCase)
            .Select(l => new RequestDestinationDto { LibraryId = l.LibraryId, Title = l.Title, IsDefault = l.IsDefault })
            .ToList();

        // Every linked library is hidden from the account: it has nowhere to send this kind.
        return new RequestDestinationChoice(offered, Blocked: offered.Count == 0);
    }

    /// <summary>
    /// Gives a request the library <paramref name="libraryId"/> (the preselected one when null)
    /// among <paramref name="choice"/>, with the profile of its destination. Refused with
    /// <see cref="MediaRequestErrorCodes.DestinationNotAvailable"/> for a library not offered.
    /// </summary>
    public async Task ApplyChoiceAsync(
        MediaRequest request, RequestDestinationChoice choice, Guid? libraryId, CancellationToken cancellationToken = default)
    {
        if (choice.Blocked)
            throw new UnprocessableEntityException(MediaRequestErrorCodes.DestinationNotAvailable);

        if (choice.Libraries.Count == 0)
        {
            await ApplyAsync(request, cancellationToken: cancellationToken);
            return;
        }

        var target = libraryId ?? RequestDestinationLocks.Preselected(choice.Libraries);
        if (choice.Libraries.All(l => l.LibraryId != target))
            throw new UnprocessableEntityException(MediaRequestErrorCodes.DestinationNotAvailable);

        var destination = await context.LibraryRequestDestinations
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.LibraryId == target, cancellationToken)
            ?? throw new UnprocessableEntityException(MediaRequestErrorCodes.DestinationNotAvailable);
        await ApplyAsync(request, destination, cancellationToken: cancellationToken);
    }

    // The library of the catalog a title belongs to already: the one of the series, or the one
    // of the artist for an artist or an album.
    private async Task<(Guid? LibraryId, string? Reason)> FindHomeAsync(
        MediaType mediaType, string providerName, string externalId, string? artistExternalId, CancellationToken cancellationToken)
    {
        var (kind, value, reason) = mediaType switch
        {
            MediaType.Serie => (MediaType.Serie, externalId, RequestDestinationLocks.SerieInCatalog),
            MediaType.MusicArtist => (MediaType.MusicArtist, externalId, RequestDestinationLocks.ArtistInCatalog),
            MediaType.MusicAlbum when !string.IsNullOrEmpty(artistExternalId) =>
                (MediaType.MusicArtist, artistExternalId, RequestDestinationLocks.ArtistInCatalog),
            _ => (mediaType, string.Empty, (string?)null)
        };
        if (reason is null)
            return (null, null);

        var match = (await ExternalCatalogMatcher.FindAsync(context, providerName, [value], cancellationToken))
            .FirstOrDefault(m => m.MediaType == kind);
        if (match == default)
            return (null, null);

        // An artist is in the libraries of its albums.
        var mediaIds = kind == MediaType.MusicArtist
            ? await context.Medias.OfType<MusicArtist>()
                .AsNoTracking()
                .Where(a => a.Id == match.MediaId)
                .SelectMany(a => a.Albums.Select(album => album.Id))
                .ToListAsync(cancellationToken)
            : [];
        mediaIds.Add(match.MediaId);

        var libraryId = await context.MediaLibraryAvailabilities
            .AsNoTracking()
            .Where(a => mediaIds.Contains(a.MediaId) && a.Library!.PeerServerId == null)
            .GroupBy(a => a.LibraryId)
            .OrderByDescending(g => g.Count())
            .Select(g => (Guid?)g.Key)
            .FirstOrDefaultAsync(cancellationToken);
        return (libraryId, libraryId is null ? null : reason);
    }

    /// <summary>
    /// The quality profiles the service of <paramref name="destination"/> lists, kept a minute.
    /// Null when the service is gone or does not answer.
    /// </summary>
    /// <param name="services">The services of the settings, with their keys.</param>
    public async Task<IReadOnlyList<ArrQualityProfileDto>?> ReadProfilesAsync(
        LibraryRequestDestination destination, IReadOnlyList<MediaServiceDto> services, CancellationToken cancellationToken = default)
    {
        if (services.FirstOrDefault(s => s.Id == destination.ServiceId) is not { } service)
            return null;

        var read = await options.ReadAsync(service, cancellationToken);
        return read.Success ? read.QualityProfiles : null;
    }

    /// <summary>
    /// Gives a request the quality profile <paramref name="qualityProfileId"/> of the service of
    /// its library, with its name. Refused with <see cref="MediaRequestErrorCodes.ProfileNotAvailable"/>
    /// when the request has no library or the service does not list that profile (or does not answer).
    /// </summary>
    public async Task ApplyProfileAsync(
        MediaRequest request, int qualityProfileId, IReadOnlyList<MediaServiceDto> services, CancellationToken cancellationToken = default)
    {
        var destination = request.DestinationLibraryId is { } libraryId
            ? await context.LibraryRequestDestinations.AsNoTracking().FirstOrDefaultAsync(d => d.LibraryId == libraryId, cancellationToken)
            : null;
        var profile = destination is null
            ? null
            : (await ReadProfilesAsync(destination, services, cancellationToken))?.FirstOrDefault(p => p.Id == qualityProfileId);
        if (profile is null)
            throw new UnprocessableEntityException(MediaRequestErrorCodes.ProfileNotAvailable);

        request.QualityProfileId = profile.Id;
        request.QualityProfileName = string.IsNullOrWhiteSpace(profile.Name) ? null : profile.Name.Trim();
    }

    /// <summary>Gives a request what another one goes to: an album its artist, a season its follow.</summary>
    public static void Inherit(MediaRequest request, MediaRequest from)
    {
        request.DestinationLibraryId = from.DestinationLibraryId;
        request.QualityProfileId = from.QualityProfileId;
        request.QualityProfileName = from.QualityProfileName;
    }
}

/// <summary>
/// The libraries an account may send a title to. <see cref="Blocked"/>: the kind has linked
/// libraries, all hidden from the account, which cannot ask for it. No library and not
/// blocked: the kind has none linked, and its requests are handled by hand.
/// </summary>
public sealed record RequestDestinationChoice(IReadOnlyList<RequestDestinationDto> Libraries, bool Blocked = false)
{
    public static readonly RequestDestinationChoice None = new([]);
}
