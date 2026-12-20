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
    /// <summary>
    /// The account that leads the request: its author, or the earliest of the others when the
    /// author withdrew. The follows it started and the albums it brought are in its name.
    /// </summary>
    public required Guid UserId { get; set; }
    public User User { get; set; } = null!;

    /// <summary>
    /// Every account waiting for the request, <see cref="UserId"/> included. A request saved
    /// before several accounts could share one may lack the row of its author: <see cref="UserId"/>
    /// still counts as one of them.
    /// </summary>
    public ICollection<MediaRequestParticipant> Participants { get; set; } = [];

    /// <summary>
    /// <see cref="MediaType.Movie"/>, <see cref="MediaType.Serie"/>, <see cref="MediaType.MusicAlbum"/>
    /// or <see cref="MediaType.MusicArtist"/>.
    /// </summary>
    public required MediaType MediaType { get; set; }

    public required string ProviderName { get; set; }
    public required string ExternalId { get; set; }

    public required string Title { get; set; }
    public int? ReleaseYear { get; set; }
    /// <summary>The address of the poster at the provider, as it was when the request was made.</summary>
    public string? PosterUrl { get; set; }

    /// <summary>
    /// The copy of <see cref="PosterUrl"/> the server keeps, downloaded after the request is saved:
    /// the address at the provider may stop answering. Null for a request made before the copy
    /// was kept, or without a poster.
    /// </summary>
    public MetadataPicture? PosterPicture { get; set; }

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

    /// <summary>
    /// A follow asked for it: an album of a followed artist that came out after the request, or
    /// a season of a followed series. It counts against no quota.
    /// </summary>
    public bool FromFollow { get; set; }

    /// <summary>
    /// For a series: the numbers of the seasons asked for, in order, separated by commas. Null for
    /// a request made before seasons could be chosen, which stands for the whole series.
    /// </summary>
    public string? Seasons { get; set; }

    /// <summary>For a series: the whole series was asked for, the seasons to come included.</summary>
    public bool WholeSeries { get; set; }

    /// <summary>For an artist: the kinds of release asked for, separated by commas.</summary>
    public string? ReleaseKinds { get; set; }

    /// <summary>For an artist: what it releases from now on is asked for too.</summary>
    public bool FollowNewReleases { get; set; }

    /// <summary>For an artist followed: what is already out is left alone.</summary>
    public bool SkipBackCatalog { get; set; }

    public MediaRequestStatus Status { get; set; } = MediaRequestStatus.Pending;
    public DateTimeOffset RequestedAt { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    /// <summary>
    /// The administrator who decided, or the account whose own requests are accepted at once
    /// (its author, or the account whose voice accepted it). Null when the threshold accepted it.
    /// </summary>
    public Guid? DecidedByUserId { get; set; }

    /// <summary>What accepted the request. Null while it waits, when it was refused, and for a request accepted before this was kept.</summary>
    public MediaRequestApproval? Approval { get; set; }
    public string? DeclineReason { get; set; }
    public string? FailureReason { get; set; }

    /// <summary>Name of the service the request was handed to. Null when an administrator handles it.</summary>
    public string? FulfillerName { get; set; }

    /// <summary>Identifier of the title at that service.</summary>
    public string? FulfillerReference { get; set; }

    public DateTimeOffset? AvailableAt { get; set; }

    /// <summary>
    /// The library the title goes to, chosen when the request was made (the default one of its
    /// type when the requester had no choice), so changing the default later moves nothing.
    /// Null for a request made before destinations, or when no library of its type had one.
    /// </summary>
    public Guid? DestinationLibraryId { get; set; }
    public Library? DestinationLibrary { get; set; }

    /// <summary>The quality profile the title is added with, kept when the request was made. Null: the one of the destination.</summary>
    public int? QualityProfileId { get; set; }

    /// <summary>The name of that profile then, shown when the service does not answer.</summary>
    public string? QualityProfileName { get; set; }

    /// <summary>An accepted request for an artist that keeps asking for what the artist releases.</summary>
    public bool IsFollowing =>
        FollowNewReleases && Status is MediaRequestStatus.Approved or MediaRequestStatus.Available or MediaRequestStatus.Failed;

    /// <summary>The title is neither in the catalog nor refused: the request still blocks a new one.</summary>
    public bool IsOpen => Status is MediaRequestStatus.Pending or MediaRequestStatus.Approved or MediaRequestStatus.Failed;

    /// <summary>The accounts waiting for the request, its lead first, each once. Reads <see cref="Participants"/> as loaded.</summary>
    public IReadOnlyList<Guid> RequesterIds =>
        Participants.OrderBy(p => p.JoinedAt).Select(p => p.UserId).Prepend(UserId).Distinct().ToList();

    /// <summary>The account waits for the request: its lead, or one that added its voice.</summary>
    public bool HasRequester(Guid userId) => UserId == userId || Participants.Any(p => p.UserId == userId);

    /// <summary>Adds an account to the ones waiting for the request, once.</summary>
    public MediaRequestParticipant AddRequester(Guid userId, DateTimeOffset joinedAt)
    {
        var existing = Participants.FirstOrDefault(p => p.UserId == userId);
        if (existing is not null)
            return existing;

        var participant = new MediaRequestParticipant { RequestId = Id, Request = this, UserId = userId, JoinedAt = joinedAt };
        Participants.Add(participant);
        return participant;
    }

    /// <summary>The seasons of <see cref="Seasons"/>. Empty when none is named.</summary>
    public IReadOnlyList<int> SeasonNumbers => ParseSeasons(Seasons);

    /// <summary>
    /// What the request costs in its quota: one unit per season for a series, one for any other
    /// title. A series asked before seasons could be chosen costs one, as it did then.
    /// </summary>
    public int QuotaCost => MediaType == MediaType.Serie ? Math.Max(1, SeasonNumbers.Count) : 1;

    /// <summary>The numbers in order, each once, separated by commas. Null when there is none.</summary>
    public static string? FormatSeasons(IEnumerable<int> seasons)
    {
        var ordered = seasons.Distinct().Order().ToList();
        return ordered.Count == 0 ? null : string.Join(',', ordered);
    }

    public static IReadOnlyList<int> ParseSeasons(string? seasons) =>
        string.IsNullOrWhiteSpace(seasons)
            ? []
            : seasons
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(part => int.TryParse(part, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number) ? number : -1)
                .Where(number => number >= 0)
                .Distinct()
                .Order()
                .ToList();
}
