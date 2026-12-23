namespace K7.Server.Application.Common.Interfaces;

/// <summary>
/// Notifies connected clients that a specific user arranged Explore or My space, so every open
/// device shows the new cards.
/// </summary>
public interface IUserCardPagesNotifier
{
    Task NotifyCardPagesUpdatedAsync(string identityUserId, CancellationToken cancellationToken = default);
}
