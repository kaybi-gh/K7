using K7.Server.Domain.Entities.Collections;

namespace K7.Server.Domain.Events;

/// <summary>
/// A title an account keeps in a wish collection reached the catalog. Raised once per account
/// and per title, outside EF SaveChanges, and published via <c>IDomainEventPublisher</c>.
/// </summary>
public class WishTitleAvailableEvent(CollectionItem item, string? userName) : BaseEvent
{
    public string MediaTitle { get; } = item.ExternalTitle ?? string.Empty;
    public int? MediaYear { get; } = item.ExternalYear;
    public MediaType MediaType { get; } = item.ExternalMediaType ?? MediaType.Movie;
    public string ProviderName { get; } = item.ProviderName ?? string.Empty;
    public string ExternalId { get; } = item.ExternalId ?? string.Empty;

    /// <summary>The poster the provider showed when the title was wished, when there is one.</summary>
    public string? PosterUrl { get; } = item.ExternalPosterUrl;

    /// <summary>The display name of the account that keeps the title in its wishes.</summary>
    public string? UserName { get; } = userName;
}
