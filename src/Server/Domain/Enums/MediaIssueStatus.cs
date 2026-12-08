namespace K7.Server.Domain.Enums;

public enum MediaIssueStatus
{
    /// <summary>Waits for an administrator.</summary>
    Open = 1,

    /// <summary>An administrator fixed what was reported.</summary>
    Resolved = 2,

    /// <summary>An administrator closed the report without a change.</summary>
    Dismissed = 3
}
