using K7.Server.Domain.Entities.Discovery;

namespace K7.Server.Domain.Events;

/// <summary>An administrator declined a request.</summary>
public class MediaRequestDeclinedEvent(MediaRequest request, string? userName)
    : MediaRequestEvent(request, userName, request.DeclineReason);
