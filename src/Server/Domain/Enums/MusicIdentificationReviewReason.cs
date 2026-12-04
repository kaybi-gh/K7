namespace K7.Server.Domain.Enums;

/// <summary>
/// Why an album identification waits for an administrator.
/// </summary>
public enum MusicIdentificationReviewReason
{
    /// <summary>No provider candidate was found by any step of the cascade.</summary>
    NoMatch = 0,

    /// <summary>Candidates were found but none scored high enough to be applied.</summary>
    AmbiguousMatch = 1,

    /// <summary>A plausible candidate was applied lightly and should be confirmed.</summary>
    UnconfirmedMatch = 2,

    /// <summary>Tags and folder names describe different albums.</summary>
    TagsAndFolderDisagree = 3
}
