using K7.Server.Domain.Enums;
using K7.Server.Domain.Events;

namespace K7.Server.Application.Features.Notifications.Services.Descriptors;

public class MediaRequestDeclinedEventDescriptor : INotificationEventDescriptor
{
    public string EventTypeName => nameof(MediaRequestDeclinedEvent);
    public string DisplayNameKey => "EventMediaRequestDeclinedEvent";
    public NotificationEventCategory Category => NotificationEventCategory.Request;
    public string DefaultTitleTemplate => "Request declined";
    public string DefaultBodyTemplate =>
        "The request of {{UserName}} for {{MediaTitle}} ({{MediaYear}}) was declined: {{Reason}}";
    public IReadOnlyList<NotificationParameterInfo> Parameters { get; } =
    [
        NotificationParams.RequestMediaTitle,
        NotificationParams.RequestMediaYear,
        NotificationParams.RequestMediaType,
        NotificationParams.RequestArtistName,
        NotificationParams.RequestFromFollow,
        NotificationParams.RequestUserName,
        NotificationParams.RequestReason,
        NotificationParams.RequestProviderName,
        NotificationParams.RequestExternalId,
        ..NotificationParams.RequestImages,
        NotificationParams.RequestId
    ];
}
