using K7.Server.Domain.Enums;

namespace K7.Shared.Dtos;

/// <summary>What takes the room on each disk the server uses.</summary>
public sealed record DiskUsageDto
{
    public required IReadOnlyList<DiskUsageDiskDto> Disks { get; init; }

    /// <summary>When the files of K7 were counted. Null until the first count ends.</summary>
    public DateTime? MeasuredAt { get; init; }

    public bool IsMeasuring { get; init; }
}

public sealed record DiskUsageDiskDto
{
    /// <summary>Name given to the volume, null when it has none.</summary>
    public string? Name { get; init; }

    /// <summary>What tells the disk apart: a drive letter, a device or a network share.</summary>
    public required string Device { get; init; }

    public required long TotalBytes { get; init; }
    public required long FreeBytes { get; init; }

    /// <summary>K7 itself runs from this disk.</summary>
    public bool HoldsApplication { get; init; }

    /// <summary>The heaviest first.</summary>
    public IReadOnlyList<DiskUsageLibraryDto> Libraries { get; init; } = [];

    /// <summary>The heaviest first.</summary>
    public IReadOnlyList<DiskUsageFilesDto> K7Files { get; init; } = [];
}

public sealed record DiskUsageLibraryDto
{
    public required Guid Id { get; init; }
    public required string Title { get; init; }
    public required LibraryMediaType MediaType { get; init; }
    public required int FileCount { get; init; }
    public required long SizeBytes { get; init; }
}

public sealed record DiskUsageFilesDto
{
    public required DiskUsageFileKind Kind { get; init; }
    public required long SizeBytes { get; init; }
}

/// <summary>Files K7 writes for itself.</summary>
public enum DiskUsageFileKind
{
    Pictures = 1,
    SeekbarThumbnails = 2,
    ThemeSongs = 3,
    Subtitles = 4,
    Transcoding = 5,
    Database = 6,
    Logs = 7
}
