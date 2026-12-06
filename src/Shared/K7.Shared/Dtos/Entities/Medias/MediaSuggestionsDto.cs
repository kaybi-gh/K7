namespace K7.Shared.Dtos.Entities.Medias;

/// <summary>The other titles of the catalog a person directed or created.</summary>
public record MediaSamePersonDto
{
    public required Guid PersonId { get; init; }
    public required string PersonName { get; init; }
    public List<LiteMediaDto> Items { get; init; } = [];
}

/// <summary>The rows of other titles shown at the bottom of the page of a movie or a serie.</summary>
public record MediaSuggestionsDto
{
    /// <summary>The titles closest to this one, closest first.</summary>
    public List<LiteMediaDto> Similar { get; init; } = [];

    /// <summary>Null when the director or creator has too few other titles in the catalog.</summary>
    public MediaSamePersonDto? SamePerson { get; init; }
}
