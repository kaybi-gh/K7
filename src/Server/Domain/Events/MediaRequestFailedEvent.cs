using K7.Server.Domain.Entities.Discovery;

namespace K7.Server.Domain.Events;

/// <summary>The service a request was handed to refused it or could not be reached.</summary>
public class MediaRequestFailedEvent(MediaRequest request, string? userName)
    : MediaRequestEvent(request, userName, request.FailureReason);
