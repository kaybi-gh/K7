using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;

namespace K7.Server.Domain.Events;

/// <summary>
/// A step in the life of a problem reported on a media. Raised outside EF SaveChanges and
/// published via <c>IDomainEventPublisher</c>. The properties are flat so a notification rule
/// can use each of them in a template or in a condition.
/// </summary>
public abstract class MediaIssueEvent : BaseEvent
{
    protected MediaIssueEvent(MediaIssue issue, string? userName)
    {
        IssueId = issue.Id;
        MediaId = issue.MediaId;
        MediaTitle = issue.Title;
        MediaSubtitle = issue.Subtitle;
        MediaType = issue.MediaType;
        Category = issue.Category;
        Problem = issue.Problem;
        TrackLabel = issue.TrackLabel;
        Comment = issue.Comment;
        UserName = userName;
        Status = issue.Status;
        ResolutionNote = issue.ResolutionNote;
    }

    public Guid IssueId { get; }
    public Guid? MediaId { get; }
    public string MediaTitle { get; }

    /// <summary>The series and the episode, or the artist, as the report shows it.</summary>
    public string? MediaSubtitle { get; }
    public MediaType MediaType { get; }
    public string Category { get; }
    public string Problem { get; }

    /// <summary>The track of sound or subtitles the problem is about, when the reporter chose one.</summary>
    public string? TrackLabel { get; }
    public string? Comment { get; }

    /// <summary>The display name of the account that reported the problem.</summary>
    public string? UserName { get; }
    public MediaIssueStatus Status { get; }

    /// <summary>What the administrator wrote when closing the problem. Null while it is open.</summary>
    public string? ResolutionNote { get; }
}
