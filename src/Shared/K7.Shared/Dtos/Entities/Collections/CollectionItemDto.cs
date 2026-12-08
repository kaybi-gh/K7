using K7.Shared.Dtos.Discovery;
using K7.Shared.Dtos.Entities.Medias;

namespace K7.Shared.Dtos.Entities.Collections;

/// <summary>
/// One entry of a collection: a media of the catalog (<see cref="Media"/>), or, in a wish
/// collection, a title the server does not have or the account may not open (<see cref="External"/>).
/// Exactly one of the two is set.
/// </summary>
public sealed record CollectionItemDto
{
    public Guid Id { get; init; }
    public Guid CollectionId { get; init; }
    public int Order { get; init; }
    public LiteMediaDto? Media { get; init; }
    public ExternalTitleDto? External { get; init; }
}
