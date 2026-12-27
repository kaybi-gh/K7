namespace K7.Shared.Dtos.Entities.Collections;

/// <summary>A wish list of the account, and whether it holds a given media of the catalog.</summary>
public sealed record MediaWishListDto
{
    /// <summary>Null for the default list of an account that has none yet: it is made when a media is added.</summary>
    public Guid? Id { get; init; }

    public required string Title { get; init; }

    public bool IsDefault { get; init; }

    /// <summary>The entry of the media in the list. Null when the list does not hold it.</summary>
    public Guid? ItemId { get; init; }
}
