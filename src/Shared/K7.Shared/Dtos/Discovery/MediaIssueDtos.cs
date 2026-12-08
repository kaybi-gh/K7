using K7.Server.Domain.Enums;

namespace K7.Shared.Dtos.Discovery;

/// <summary>A problem reported on a media of the catalog, as its reporter and the administrators read it.</summary>
public sealed record MediaIssueDto
{
    public required Guid Id { get; init; }

    /// <summary>The media of the catalog. Null once it was deleted: the title still reads.</summary>
    public Guid? MediaId { get; init; }
    public required MediaType MediaType { get; init; }
    public required string Title { get; init; }

    /// <summary>The series and the episode, or the artist, as the report shows it.</summary>
    public string? Subtitle { get; init; }

    /// <summary>
    /// What the address of the media needs beside its id: the series of a season or of an
    /// episode, the album of a track. Null when the media is gone or needs nothing.
    /// </summary>
    public Guid? ParentMediaId { get; init; }
    public int? SeasonNumber { get; init; }
    public int? EpisodeNumber { get; init; }

    /// <summary>One of <see cref="MediaIssueCatalog.Categories"/>.</summary>
    public required string Category { get; init; }

    /// <summary>One of <see cref="MediaIssueCatalog.Problems"/>.</summary>
    public required string Problem { get; init; }
    public int? TrackIndex { get; init; }
    public string? TrackLabel { get; init; }
    public string? Comment { get; init; }

    /// <summary>The playback report sent along, while the server keeps it.</summary>
    public Guid? ClientReportId { get; init; }

    public required MediaIssueStatus Status { get; init; }
    public required Guid ReportedByUserId { get; init; }
    public string? ReportedByName { get; init; }
    public required DateTimeOffset Created { get; init; }
    public string? ResolutionNote { get; init; }
    public string? ResolvedByName { get; init; }
    public DateTimeOffset? ResolvedAt { get; init; }
}

/// <summary>Body of <c>POST /api/media-issues</c>.</summary>
public sealed record CreateMediaIssueRequest
{
    public Guid MediaId { get; init; }

    /// <summary>One of <see cref="MediaIssueCatalog.Categories"/> that fits the media.</summary>
    public string Category { get; init; } = "";

    /// <summary>One of the problems of that category.</summary>
    public string Problem { get; init; } = "";

    /// <summary>For sound or subtitles of a movie or an episode: the track, or null when the reporter does not know.</summary>
    public int? TrackIndex { get; init; }
    public string? TrackLabel { get; init; }
    public string? Comment { get; init; }

    /// <summary>The playback report the client just sent, when it could.</summary>
    public Guid? ClientReportId { get; init; }
}

/// <summary>Body of the resolve and dismiss routes of the administrators.</summary>
public sealed record CloseMediaIssueRequest
{
    public string? Note { get; init; }
}

/// <summary>Why the server refused a report, in the problem detail of a 422.</summary>
public static class MediaIssueErrorCodes
{
    /// <summary>The account already has an open report of the same problem on the same media.</summary>
    public const string AlreadyReported = "AlreadyReported";

    /// <summary>Only an open problem can be resolved or dismissed.</summary>
    public const string NotOpen = "NotOpen";

    /// <summary>Only a closed problem can be reopened.</summary>
    public const string AlreadyOpen = "AlreadyOpen";
}

/// <summary>The answer to a report: the problem saved, or the code the server refused it with.</summary>
public sealed record MediaIssueResult(MediaIssueDto? Issue, string? ErrorCode)
{
    public bool Succeeded => Issue is not null;
}
