namespace K7.Server.Domain.Enums;

/// <summary>What accepted a media request. Stored as a number: only add values at the end.</summary>
public enum MediaRequestApproval
{
    /// <summary>An administrator, from the list of requests.</summary>
    Administrator = 1,

    /// <summary>Its author, whose own requests are accepted at once (an administrator, or the server approving on its own).</summary>
    AutoApproval = 2,

    /// <summary>The voice of an account whose requests are accepted at once, added to the waiting request.</summary>
    Voice = 3,

    /// <summary>The number of accounts waiting for it reached the threshold of its kind.</summary>
    Threshold = 4
}
