namespace K7.Shared.Enums;

/// <summary>
/// How the page of a collection first shows its titles. The view picked on a collection is
/// remembered for it and wins. Stored in preferences: only add values at the end.
/// </summary>
public enum MediaPageView
{
    Grid,
    List,
    Table,

    /// <summary>The grid with wide pictures instead of posters.</summary>
    Gallery
}
