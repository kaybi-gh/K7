using K7.Server.Domain.Entities.Discovery;

namespace K7.Server.Domain.Events;

/// <summary>
/// A title an account keeps in its watchlist reached the catalog. Raised once per account and
/// per title, outside EF SaveChanges, and published via <c>IDomainEventPublisher</c>.
/// </summary>
public class WatchlistTitleAvailableEvent(WatchlistItem item, string? userName) : BaseEvent
{
    public string MediaTitle { get; } = item.Title;
    public int? MediaYear { get; } = item.ReleaseYear;
    public MediaType MediaType { get; } = item.MediaType;
    public string ProviderName { get; } = item.ProviderName;
    public string ExternalId { get; } = item.ExternalId;

    /// <summary>The display name of the account that keeps the title in its watchlist.</summary>
    public string? UserName { get; } = userName;
}
