using K7.Server.Domain.Enums;
using K7.Server.Domain.Events;

namespace K7.Server.Application.Features.Notifications.Services.Descriptors;

public class MediaIssueOpenedEventDescriptor : INotificationEventDescriptor
{
    public string EventTypeName => nameof(MediaIssueOpenedEvent);
    public string DisplayNameKey => "EventMediaIssueOpenedEvent";
    public NotificationEventCategory Category => NotificationEventCategory.Request;
    public string DefaultTitleTemplate => "Problem reported";
    public string DefaultBodyTemplate =>
        "{{UserName}} reports a problem on {{MediaTitle}}: {{Problem}}.";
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
        NotificationParams.IssueMediaId,
        NotificationParams.IssueId
    ];
}
