using System.Text.Json;
using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Features.Discovery.Queries.GetExternalAlbumPreviews;

/// <summary>
/// A short part of each track of an album the server does not have, to hear before asking for
/// it. The previews come from another service than the album and are an extra: an album the
/// service does not have, or a service that does not answer, gives no preview and no error.
/// The addresses stop working after a few minutes, so nothing here is kept: the page asks
/// again before it plays an old one.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record GetExternalAlbumPreviewsQuery(string ExternalId) : IRequest<ExternalAlbumPreviewsDto>;

public class GetExternalAlbumPreviewsQueryHandler(
    IUser currentUser,
    IDiscoveryAccessService accessService,
    ExternalCatalogService catalog,
    IMusicPreviewProvider previews,
    ILogger<GetExternalAlbumPreviewsQueryHandler> logger)
    : IRequestHandler<GetExternalAlbumPreviewsQuery, ExternalAlbumPreviewsDto>
{
    private static readonly ExternalAlbumPreviewsDto _none = new();

    public async Task<ExternalAlbumPreviewsDto> Handle(GetExternalAlbumPreviewsQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is null)
            throw new ForbiddenAccessException();

        var access = await accessService.GetAsync(cancellationToken);
        if (!access.CanDiscover(MediaType.MusicAlbum))
            throw new ForbiddenAccessException();

        if (!access.Settings.MusicPreviewsEnabled || string.IsNullOrWhiteSpace(request.ExternalId))
            return _none;

        var details = await catalog.GetDetailsAsync(MediaType.MusicAlbum, request.ExternalId, cancellationToken);
        if (details is null)
            return _none;

        if (!catalog.IsAllowed(details, access.AgeGate))
            throw new ForbiddenAccessException();

        var artist = details.Title.Subtitle;
        var tracks = details.Tracks ?? [];
        if (string.IsNullOrWhiteSpace(artist) || tracks.Count == 0)
            return _none;

        IReadOnlyList<MusicPreviewTrack> found;
        try
        {
            found = await previews.GetAlbumTracksAsync(artist, details.Title.Title, tracks.Count, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "{Service} gave no preview for album {ExternalId}", previews.Name, request.ExternalId);
            return _none;
        }

        var matched = MusicPreviewMatcher.Match(tracks, found);
        if (matched.Count == 0)
            return _none;

        return new ExternalAlbumPreviewsDto
        {
            Source = previews.Name,
            Tracks = tracks
                .Where(track => matched.ContainsKey(track.Position))
                .Select(track => new ExternalTrackPreviewDto { Position = track.Position, Url = matched[track.Position] })
                .ToList()
        };
    }
}
