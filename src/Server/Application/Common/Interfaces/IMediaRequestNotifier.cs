using K7.Server.Domain.Enums;

namespace K7.Server.Application.Common.Interfaces;

/// <summary>Tells the connected clients of one user that the state of a request or of a problem report changed.</summary>
public interface IMediaRequestNotifier
{
    Task NotifyMediaRequestUpdatedAsync(
        string identityUserId,
        MediaType mediaType,
        string externalId,
        MediaRequestStatus status,
        CancellationToken cancellationToken = default);

    /// <summary>Tells the connected clients of one user that a problem they reported changed.</summary>
    Task NotifyMediaIssueUpdatedAsync(
        string identityUserId,
        Guid issueId,
        MediaIssueStatus status,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Tells the connected administrators that what waits for them changed: a request or a
    /// problem report came in, or one was settled.
    /// </summary>
    Task NotifyAdminRequestQueueChangedAsync(CancellationToken cancellationToken = default);
}
