namespace K7.Shared.Enums;

/// <summary>
/// Where the title stands in the full screen music player, on phones and in the centered layout. Stored in preferences: only add values at the end.
/// </summary>
public enum AudioTitlePosition
{
    /// <summary>Between the cover and the controls. The default.</summary>
    Below,

    /// <summary>Over the cover.</summary>
    Above
}
