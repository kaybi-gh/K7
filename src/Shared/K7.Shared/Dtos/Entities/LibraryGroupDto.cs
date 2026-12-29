using K7.Server.Domain.Enums;

namespace K7.Shared.Dtos.Entities;

public sealed record LibraryGroupDto
{
    public required Guid Id { get; init; }
    public required string Title { get; init; }
    public required LibraryMediaType MediaType { get; init; }
    public string? Description { get; init; }
    public string? Icon { get; init; }
    public string? CardColor { get; init; }
    public ExploreTapAction ExploreTapAction { get; init; } = ExploreTapAction.Suggestions;
    public Guid? CoverPictureId { get; init; }
    public string? CoverDominantColor { get; init; }

    /// <summary>
    /// The picture of the card while the group has none of its own: the backdrop of its first title
    /// rated for every audience. Filled even when it has one, only by the whole list.
    /// </summary>
    public Guid? DefaultCoverPictureId { get; init; }
    public string? DefaultCoverDominantColor { get; init; }

    public IReadOnlyList<Guid> LibraryIds { get; init; } = [];

    /// <summary>
    /// The libraries of the group the user sees, by title. Only filled by the paged list: null from the
    /// others and from older servers.
    /// </summary>
    public IReadOnlyList<LibraryGroupLibraryDto>? Libraries { get; init; }
}

public sealed record LibraryGroupLibraryDto
{
    public required Guid Id { get; init; }
    public required string Title { get; init; }
    public required LibraryMediaType MediaType { get; init; }
}
