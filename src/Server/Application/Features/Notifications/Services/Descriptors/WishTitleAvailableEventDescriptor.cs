using K7.Server.Domain.Enums;
using K7.Server.Domain.Events;

namespace K7.Server.Application.Features.Notifications.Services.Descriptors;

public class WishTitleAvailableEventDescriptor : INotificationEventDescriptor
{
    public string EventTypeName => nameof(WishTitleAvailableEvent);
    public string DisplayNameKey => "EventWishTitleAvailableEvent";
    public NotificationEventCategory Category => NotificationEventCategory.Request;
    public string DefaultTitleTemplate => "Wished title available";
    public string DefaultBodyTemplate =>
        "{{MediaTitle}} ({{MediaYear}}), in the wishes of {{UserName}}, is now on the server.";
    public IReadOnlyList<NotificationParameterInfo> Parameters { get; } =
    [
        NotificationParams.RequestMediaTitle,
        NotificationParams.RequestMediaYear,
        NotificationParams.RequestMediaType,
        NotificationParams.RequestUserName,
        NotificationParams.RequestProviderName,
        NotificationParams.RequestExternalId,
        ..NotificationParams.RequestImages
    ];
}
