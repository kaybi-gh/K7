using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities;

namespace K7.Shared.Dtos.Diagnostics;

public sealed record DiagnosticItemDto
{
    public required Guid EntityId { get; init; }
    public required string EntityName { get; init; }
    public required DiagnosticEntityType EntityType { get; init; }
    public required Guid LibraryId { get; init; }
    public required string LibraryTitle { get; init; }
    public required IReadOnlyList<DiagnosticIssue> Issues { get; init; }
    public required DiagnosticSeverity Severity { get; init; }

    public string? DetailText { get; init; }
    public string? MediaUrl { get; init; }
    public MediaType? MediaType { get; init; }
    public MediaIdentificationDto? Identification { get; init; }
    public IReadOnlyList<string>? MissingPictureTypes { get; init; }
    /// <summary>When <see cref="DiagnosticIssue.MissingIntroOutro"/> is set: "Intro" and/or "Outro".</summary>
    public IReadOnlyList<string>? MissingIntroOutroTypes { get; init; }
    public DateTimeOffset? LastMetadataRefreshedAt { get; init; }
    public int? MetadataRefreshIntervalDays { get; init; }
    /// <summary>Set when <see cref="DiagnosticIssue.MusicIdentificationReview"/> is listed on the row.</summary>
    public MusicIdentificationReviewDto? MusicIdentificationReview { get; init; }
}
