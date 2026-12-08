using K7.Server.Domain.Entities.Discovery;

namespace K7.Server.Domain.Events;

/// <summary>An administrator resolved or dismissed a problem: <see cref="MediaIssueEvent.Status"/> tells which.</summary>
public class MediaIssueClosedEvent(MediaIssue issue, string? userName)
    : MediaIssueEvent(issue, userName);
