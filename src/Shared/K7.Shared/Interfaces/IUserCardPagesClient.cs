namespace K7.Shared.Interfaces;

/// <summary>
/// Client-side interface for SignalR updates of the pages of cards (Explore and My space).
/// </summary>
public interface IUserCardPagesClient
{
    /// <summary>
    /// The connected user arranged a page of cards on one of their devices: an open one is to
    /// read its arrangement again.
    /// </summary>
    Task ReceiveCardPagesUpdated();
}
