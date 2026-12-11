using K7.Server.Domain.Enums;

namespace K7.Shared.Interfaces;

/// <summary>
/// Client-side interface for media request and problem report SignalR updates.
/// </summary>
public interface IMediaRequestClient
{
    /// <summary>
    /// Receives the new state of a request the user sent, identified by its title at the provider.
    /// </summary>
    Task ReceiveMediaRequestUpdated(MediaType mediaType, string externalId, MediaRequestStatus status);

    /// <summary>Receives the new state of a problem the user reported.</summary>
    Task ReceiveMediaIssueUpdated(Guid issueId, MediaIssueStatus status);

    /// <summary>
    /// Tells an administrator that what waits for a decision changed (a request or a problem
    /// report came in, or one was settled): the number is read again.
    /// </summary>
    Task ReceiveAdminRequestQueueChanged();
}
