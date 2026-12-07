using K7.Server.Domain.Entities.Discovery;

namespace K7.Server.Domain.Events;

/// <summary>The title of a request reached the catalog.</summary>
public class MediaRequestAvailableEvent(MediaRequest request, string? userName)
    : MediaRequestEvent(request, userName, null);
