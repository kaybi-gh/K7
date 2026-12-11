using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.MediaRequests.Services;

/// <summary>
/// What the count on the avatar counts: the requests of an account that reached a state worth
/// telling (refused, failed, arrived) after the account last opened "My requests". A request
/// that is approved or still searching is on its way: it is not news yet.
/// </summary>
public static class MediaRequestNews
{
    /// <summary>
    /// A change older than this is not news any more, seen or not. It also bounds the count of
    /// an account that never opened the page since the count exists, so its whole history does
    /// not show up at once.
    /// </summary>
    public static readonly TimeSpan Window = TimeSpan.FromDays(30);

    public static readonly MediaRequestStatus[] Statuses =
        [MediaRequestStatus.Declined, MediaRequestStatus.Failed, MediaRequestStatus.Available];

    public static bool IsNewsStatus(MediaRequestStatus status) => Statuses.Contains(status);

    /// <summary>
    /// When the request reached its state. A refusal and an arrival keep their own date; a
    /// failure has none, so the last change of the request stands for it.
    /// </summary>
    public static DateTimeOffset? ChangedAt(MediaRequestStatus status, DateTimeOffset? decidedAt, DateTimeOffset? availableAt, DateTimeOffset lastModified) =>
        status switch
        {
            MediaRequestStatus.Declined => decidedAt ?? lastModified,
            MediaRequestStatus.Available => availableAt ?? lastModified,
            MediaRequestStatus.Failed => lastModified,
            _ => null
        };

    public static DateTimeOffset? ChangedAt(MediaRequest request) =>
        ChangedAt(request.Status, request.DecidedAt, request.AvailableAt, request.LastModified);

    /// <summary>The time after which a change counts: the last visit, or the start of the window when it is later.</summary>
    public static DateTimeOffset Since(DateTimeOffset? seenAt, DateTimeOffset now)
    {
        var windowStart = now - Window;
        return seenAt is { } seen && seen > windowStart ? seen : windowStart;
    }

    public static bool IsNews(MediaRequestStatus status, DateTimeOffset? changedAt, DateTimeOffset since) =>
        IsNewsStatus(status) && changedAt is { } at && at > since;
}
