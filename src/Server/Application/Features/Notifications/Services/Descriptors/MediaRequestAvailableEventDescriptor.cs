using K7.Server.Domain.Enums;
using K7.Server.Domain.Events;

namespace K7.Server.Application.Features.Notifications.Services.Descriptors;

public class MediaRequestAvailableEventDescriptor : INotificationEventDescriptor
{
    public string EventTypeName => nameof(MediaRequestAvailableEvent);
    public string DisplayNameKey => "EventMediaRequestAvailableEvent";
    public NotificationEventCategory Category => NotificationEventCategory.Request;
    public string DefaultTitleTemplate => "Requested title available";
    public string DefaultBodyTemplate =>
        "{{MediaTitle}} ({{MediaYear}}), asked by {{UserName}}, is now on the server.";
    public IReadOnlyList<NotificationParameterInfo> Parameters { get; } =
    [
        NotificationParams.RequestMediaTitle,
        NotificationParams.RequestMediaYear,
        NotificationParams.RequestMediaType,
        NotificationParams.RequestArtistName,
        NotificationParams.RequestFromFollow,
        NotificationParams.RequestUserName,
        NotificationParams.RequestFulfillerName,
        NotificationParams.RequestProviderName,
        NotificationParams.RequestExternalId,
        ..NotificationParams.RequestImages,
        NotificationParams.RequestId
    ];
}
