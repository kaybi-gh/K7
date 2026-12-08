using K7.Server.Domain.Enums;
using K7.Server.Domain.Events;

namespace K7.Server.Application.Features.Notifications.Services.Descriptors;

public class MediaIssueClosedEventDescriptor : INotificationEventDescriptor
{
    public string EventTypeName => nameof(MediaIssueClosedEvent);
    public string DisplayNameKey => "EventMediaIssueClosedEvent";
    public NotificationEventCategory Category => NotificationEventCategory.Request;
    public string DefaultTitleTemplate => "Problem closed";
    public string DefaultBodyTemplate =>
        "The problem {{UserName}} reported on {{MediaTitle}} is {{Status}}: {{ResolutionNote}}";
    public IReadOnlyList<NotificationParameterInfo> Parameters { get; } =
    [
        NotificationParams.IssueMediaTitle,
        NotificationParams.IssueMediaSubtitle,
        NotificationParams.IssueMediaType,
        NotificationParams.IssueCategory,
        NotificationParams.IssueProblem,
        NotificationParams.IssueTrackLabel,
        NotificationParams.IssueComment,
        NotificationParams.IssueUserName,
        NotificationParams.IssueStatus,
        NotificationParams.IssueResolutionNote,
        NotificationParams.IssueMediaId,
        NotificationParams.IssueId
    ];
}
