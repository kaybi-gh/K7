using K7.Server.Domain.Entities.Discovery;

namespace K7.Server.Domain.Events;

/// <summary>A request waits for an administrator to approve or decline it.</summary>
public class MediaRequestPendingEvent(MediaRequest request, string? userName)
    : MediaRequestEvent(request, userName, null);
