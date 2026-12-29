using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities;

namespace K7.Shared.Dtos.Diagnostics;

/// <summary>The groups of duplicates to settle, the first ones only when there are many.</summary>
public sealed record DuplicateGroupsDto
{
    public required int TotalCount { get; init; }
    public required IReadOnlyList<DuplicateGroupDto> Groups { get; init; }
}

/// <summary>Entries that share a provider id. The fullest one comes first.</summary>
public sealed record DuplicateGroupDto
{
    /// <summary>
    /// False for entries of different types, or tracks of different albums: at least one has the wrong
    /// id, and has to be identified again.
    /// </summary>
    public required bool CanMerge { get; init; }
    public required IReadOnlyList<DuplicateEntryDto> Entries { get; init; }
}

public sealed record DuplicateEntryDto
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public int? Year { get; init; }

    /// <summary>Null for a person.</summary>
    public MediaType? MediaType { get; init; }
    public Guid? LibraryId { get; init; }
    public string? Url { get; init; }
    public MetadataPictureDto? Picture { get; init; }

    /// <summary>The first file, when the entry has files of its own.</summary>
    public string? FileName { get; init; }
    public VideoResolutionIdentifier? VideoResolution { get; init; }
    public long FilesSizeBytes { get; init; }
    public int FileCount { get; init; }

    /// <summary>Episodes of a series, tracks of an album, albums of an artist, roles of a person.</summary>
    public int? ContentCount { get; init; }
    public int PlayedByCount { get; init; }
    public int ReviewCount { get; init; }
}
