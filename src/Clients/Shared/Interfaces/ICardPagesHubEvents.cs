namespace K7.Clients.Shared.Interfaces;

/// <summary>
/// SignalR hub event for the pages of cards (implemented by <see cref="Services.K7HubClient"/>).
/// </summary>
public interface ICardPagesHubEvents
{
    /// <summary>The user arranged Explore or My space on one of their devices.</summary>
    event Action? CardPagesUpdated;
}
