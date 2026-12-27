namespace K7.Shared.Enums;

/// <summary>
/// What stands behind the page of an album or of a playlist. Stored in preferences: only add
/// values at the end.
/// </summary>
public enum MediaPageBackground
{
    /// <summary>A wash of the main color of the cover, like the pages of movies. The default.</summary>
    Wash,

    /// <summary>The plain background of the theme.</summary>
    Theme,

    /// <summary>The cover itself, blurred.</summary>
    Blur
}
