using K7.Server.Domain.Enums;
using K7.Server.Domain.Events;

namespace K7.Server.Application.Features.Notifications.Services.Descriptors;

public class MediaRequestPendingEventDescriptor : INotificationEventDescriptor
{
    public string EventTypeName => nameof(MediaRequestPendingEvent);
    public string DisplayNameKey => "EventMediaRequestPendingEvent";
    public NotificationEventCategory Category => NotificationEventCategory.Request;
    public string DefaultTitleTemplate => "Request waiting for approval";
    public string DefaultBodyTemplate =>
        "{{UserName}} asks for {{MediaTitle}} ({{MediaYear}}).";
    public IReadOnlyList<NotificationParameterInfo> Parameters { get; } =
    [
        NotificationParams.RequestMediaTitle,
        NotificationParams.RequestMediaYear,
        NotificationParams.RequestMediaType,
        NotificationParams.RequestArtistName,
        NotificationParams.RequestFromFollow,
        NotificationParams.RequestUserName,
        NotificationParams.RequestProviderName,
        NotificationParams.RequestExternalId,
        ..NotificationParams.RequestImages,
        NotificationParams.RequestId
    ];
}
