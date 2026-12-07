using K7.Server.Domain.Common;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;

namespace K7.Server.Domain.Entities.Discovery;

/// <summary>
/// A user asking for a title the server does not have: a movie, a series, an album, or a whole
/// artist. A request for an artist is split into one request per album when it is approved
/// (<see cref="ParentRequestId"/>), so each album is handed over and followed on its own.
/// </summary>
public class MediaRequest : BaseAuditableEntity
{
    public required Guid UserId { get; set; }
    public User User { get; set; } = null!;

    /// <summary>
    /// <see cref="MediaType.Movie"/>, <see cref="MediaType.Serie"/>, <see cref="MediaType.MusicAlbum"/>
    /// or <see cref="MediaType.MusicArtist"/>.
    /// </summary>
    public required MediaType MediaType { get; set; }

    public required string ProviderName { get; set; }
    public required string ExternalId { get; set; }

    public required string Title { get; set; }
    public int? ReleaseYear { get; set; }
    public string? PosterUrl { get; set; }

    /// <summary>The artist of an album, as shown under its title.</summary>
    public string? Subtitle { get; set; }

    /// <summary>For an album: album, EP, single or other.</summary>
    public string? ReleaseKind { get; set; }

    /// <summary>For an album: the identifier of its artist at the provider.</summary>
    public string? ArtistExternalId { get; set; }

    /// <summary>For an album asked along with its artist: the request for the artist.</summary>
    public Guid? ParentRequestId { get; set; }
    public MediaRequest? ParentRequest { get; set; }
    public ICollection<MediaRequest> ChildRequests { get; set; } = [];

    /// <summary>For an album of an artist request: it came out after the request, and the follow asked for it.</summary>
    public bool FromFollow { get; set; }

    /// <summary>For an artist: the kinds of release asked for, separated by commas.</summary>
    public string? ReleaseKinds { get; set; }

    /// <summary>For an artist: what it releases from now on is asked for too.</summary>
    public bool FollowNewReleases { get; set; }

    /// <summary>For an artist followed: what is already out is left alone.</summary>
    public bool SkipBackCatalog { get; set; }

    public MediaRequestStatus Status { get; set; } = MediaRequestStatus.Pending;
    public DateTimeOffset RequestedAt { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }
    public Guid? DecidedByUserId { get; set; }
    public string? DeclineReason { get; set; }
    public string? FailureReason { get; set; }

    /// <summary>Name of the service the request was handed to. Null when an administrator handles it.</summary>
    public string? FulfillerName { get; set; }

    /// <summary>Identifier of the title at that service.</summary>
    public string? FulfillerReference { get; set; }

    public DateTimeOffset? AvailableAt { get; set; }

    /// <summary>An accepted request for an artist that keeps asking for what the artist releases.</summary>
    public bool IsFollowing =>
        FollowNewReleases && Status is MediaRequestStatus.Approved or MediaRequestStatus.Available or MediaRequestStatus.Failed;

    /// <summary>The title is neither in the catalog nor refused: the request still blocks a new one.</summary>
    public bool IsOpen => Status is MediaRequestStatus.Pending or MediaRequestStatus.Approved or MediaRequestStatus.Failed;
}
