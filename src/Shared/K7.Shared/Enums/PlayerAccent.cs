namespace K7.Shared.Enums;

/// <summary>
/// Color of the active parts of a player (progress, main button). Stored in preferences: only
/// add values at the end.
/// </summary>
public enum PlayerAccent
{
    /// <summary>The color of what plays: its cover for music, its backdrop for a video.</summary>
    Auto,

    /// <summary>The accent color of the theme.</summary>
    Theme,

    /// <summary>A color picked by the user.</summary>
    Custom
}
