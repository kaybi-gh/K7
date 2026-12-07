using K7.Server.Domain.Entities.Discovery;

namespace K7.Server.Domain.Events;

/// <summary>A request was approved and handed to the configured service, if any.</summary>
public class MediaRequestApprovedEvent(MediaRequest request, string? userName)
    : MediaRequestEvent(request, userName, null);
