using K7.Server.Domain.Entities.Discovery;

namespace K7.Server.Domain.Events;

/// <summary>A user reported a problem on a media: it waits for an administrator.</summary>
public class MediaIssueOpenedEvent(MediaIssue issue, string? userName)
    : MediaIssueEvent(issue, userName);
