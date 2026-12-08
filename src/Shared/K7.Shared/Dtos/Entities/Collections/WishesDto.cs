namespace K7.Shared.Dtos.Entities.Collections;

/// <summary>The default wish collection of the signed-in account, made the first time it is asked for.</summary>
public sealed record WishesDto
{
    /// <summary>
    /// The title the server gives a default wish collection (same as the server constant). A
    /// client shows it in its own language while the owner keeps it.
    /// </summary>
    public const string DefaultTitle = "My wishes";

    public required Guid CollectionId { get; init; }
    public required string Title { get; init; }
    public bool IsHidden { get; init; }
}
