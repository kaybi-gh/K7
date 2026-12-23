namespace K7.Shared.Dtos.CustomNav;

/// <summary>
/// How a page of cards is arranged. A card of the page that has no entry is shown after the
/// others, so a new library group or a new page of K7 never goes unnoticed.
/// </summary>
public sealed record CardPageLayoutDto
{
    public IReadOnlyList<CardPageEntryDto> Entries { get; init; } = [];
}

/// <summary>One card, in the order of the page: a card K7 puts there, or an added one.</summary>
public sealed record CardPageEntryDto
{
    /// <summary>Key of a card of the page (see <c>CardPageCards</c>). Null for an added card.</summary>
    public string? Card { get; init; }

    /// <summary>The card of the page is not shown.</summary>
    public bool Hidden { get; init; }

    /// <summary>The added card. Null for a card of the page.</summary>
    public CustomNavItemDto? Item { get; init; }
}
