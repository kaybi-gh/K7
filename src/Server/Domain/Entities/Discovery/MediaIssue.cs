using K7.Server.Domain.Common;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;

namespace K7.Server.Domain.Entities.Discovery;

/// <summary>
/// A problem a user reports on a media of the catalog: a wrong file, a sound out of sync, a
/// wrong poster. The title of the media is copied on the row, so the report still reads once
/// the media is gone (<see cref="MediaId"/> is then cleared).
/// </summary>
public class MediaIssue : BaseAuditableEntity
{
    public required Guid UserId { get; set; }
    public User User { get; set; } = null!;

    /// <summary>The media of the catalog. Null once it was deleted.</summary>
    public Guid? MediaId { get; set; }

    public required MediaType MediaType { get; set; }

    /// <summary>The title of the media when the report was sent.</summary>
    public required string Title { get; set; }

    /// <summary>What places the media: the series and the episode, the artist of an album or of a track.</summary>
    public string? Subtitle { get; set; }

    /// <summary>One of the categories of the shared catalogue of problems.</summary>
    public required string Category { get; set; }

    /// <summary>One of the problems of that category.</summary>
    public required string Problem { get; set; }

    /// <summary>For a problem of sound or subtitles: the index of the track in the file.</summary>
    public int? TrackIndex { get; set; }

    /// <summary>How the track read when the report was sent: language, codec, name.</summary>
    public string? TrackLabel { get; set; }

    public string? Comment { get; set; }

    /// <summary>The playback report the client sent along, when it could.</summary>
    public Guid? ClientReportId { get; set; }

    public MediaIssueStatus Status { get; set; } = MediaIssueStatus.Open;
    public DateTimeOffset ReportedAt { get; set; }

    public string? ResolutionNote { get; set; }
    public Guid? ResolvedByUserId { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }

    public bool IsOpen => Status == MediaIssueStatus.Open;
}
