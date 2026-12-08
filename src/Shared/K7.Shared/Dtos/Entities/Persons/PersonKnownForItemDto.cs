using K7.Server.Domain.Enums;

namespace K7.Shared.Dtos.Entities.Persons;

/// <summary>The kinds of title a credit of the provider can be, as <see cref="PersonKnownForItemDto.MediaType"/> gives them.</summary>
public static class PersonKnownForMediaTypes
{
    public const string Movie = "movie";
    public const string Show = "tv";

    public static bool IsShow(string? mediaType) => string.Equals(mediaType, Show, StringComparison.OrdinalIgnoreCase);
}

public record PersonKnownForItemDto
{
    public required string ExternalId { get; init; }
    public required string Title { get; init; }
    public int? Year { get; init; }
    public required string MediaType { get; init; }
    public string? PosterUrl { get; init; }

    /// <summary>The signed-in account keeps the title in its default wish collection.</summary>
    public bool InWishes { get; init; }

    /// <summary>Where the request for the title stands, when someone asked for it.</summary>
    public MediaRequestStatus? RequestStatus { get; init; }
}
