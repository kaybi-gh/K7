using K7.Server.Domain.Entities.Discovery;

namespace K7.Server.Domain.Events;

/// <summary>
/// A step in the life of a media request. Raised outside EF SaveChanges and published via
/// <c>IDomainEventPublisher</c>. The properties are flat so a notification rule can use each
/// of them in a template or in a condition.
/// </summary>
public abstract class MediaRequestEvent : BaseEvent
{
    protected MediaRequestEvent(MediaRequest request, string? userName, string? reason)
    {
        RequestId = request.Id;
        MediaTitle = request.Title;
        MediaYear = request.ReleaseYear;
        MediaType = request.MediaType;
        ArtistName = request.Subtitle;
        FromFollow = request.FromFollow;
        ProviderName = request.ProviderName;
        ExternalId = request.ExternalId;
        UserName = userName;
        Reason = reason;
        FulfillerName = request.FulfillerName;
        PosterUrl = request.PosterUrl;
    }

    public Guid RequestId { get; }
    public string MediaTitle { get; }
    public int? MediaYear { get; }
    public MediaType MediaType { get; }

    /// <summary>The artist of an album. Null for any other kind of title.</summary>
    public string? ArtistName { get; }

    /// <summary>The album came out after its artist was asked for, and the follow asked for it.</summary>
    public bool FromFollow { get; }
    public string ProviderName { get; }
    public string ExternalId { get; }

    /// <summary>The display name of the account that asked.</summary>
    public string? UserName { get; }

    /// <summary>Why the request was declined or why it failed. Null for the other steps.</summary>
    public string? Reason { get; }

    /// <summary>The service the request was handed to, when there is one.</summary>
    public string? FulfillerName { get; }

    /// <summary>The poster the provider showed when the title was asked for, when there is one.</summary>
    public string? PosterUrl { get; }
}
