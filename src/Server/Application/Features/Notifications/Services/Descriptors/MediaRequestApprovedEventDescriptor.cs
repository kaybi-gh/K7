using K7.Server.Domain.Enums;
using K7.Server.Domain.Events;

namespace K7.Server.Application.Features.Notifications.Services.Descriptors;

public class MediaRequestApprovedEventDescriptor : INotificationEventDescriptor
{
    public string EventTypeName => nameof(MediaRequestApprovedEvent);
    public string DisplayNameKey => "EventMediaRequestApprovedEvent";
    public NotificationEventCategory Category => NotificationEventCategory.Request;
    public string DefaultTitleTemplate => "Request approved";
    public string DefaultBodyTemplate =>
        "The request of {{UserName}} for {{MediaTitle}} ({{MediaYear}}) was approved.";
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
