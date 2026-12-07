using K7.Server.Domain.Enums;
using K7.Server.Domain.Events;

namespace K7.Server.Application.Features.Notifications.Services.Descriptors;

public class WatchlistTitleAvailableEventDescriptor : INotificationEventDescriptor
{
    public string EventTypeName => nameof(WatchlistTitleAvailableEvent);
    public string DisplayNameKey => "EventWatchlistTitleAvailableEvent";
    public NotificationEventCategory Category => NotificationEventCategory.Request;
    public string DefaultTitleTemplate => "Watchlist title available";
    public string DefaultBodyTemplate =>
        "{{MediaTitle}} ({{MediaYear}}), in the watchlist of {{UserName}}, is now on the server.";
    public IReadOnlyList<NotificationParameterInfo> Parameters { get; } =
    [
        NotificationParams.RequestMediaTitle,
        NotificationParams.RequestMediaYear,
        NotificationParams.RequestMediaType,
        NotificationParams.RequestUserName,
        NotificationParams.RequestProviderName,
        NotificationParams.RequestExternalId
    ];
}
