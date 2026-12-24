using K7.Shared.Dtos;
using K7.Shared.Dtos.Notifications;
using K7.Shared.Dtos.Requests;

namespace K7.Shared.Interfaces;

public interface INotificationAdminService
{
    Task<List<NotificationRuleDto>> GetNotificationRulesAsync(CancellationToken cancellationToken = default);

    /// <summary>One page of the notification rules. See <see cref="PaginatedListDto{T}.FilteredByServer"/> for older servers.</summary>
    Task<PaginatedListDto<NotificationRuleDto>> GetNotificationRulesPageAsync(NotificationRulesPageRequest request, int pageNumber, int pageSize, CancellationToken cancellationToken = default);
    Task<NotificationRuleDto> GetNotificationRuleAsync(Guid id, CancellationToken cancellationToken = default);
    Task<Guid> CreateNotificationRuleAsync(CreateNotificationRuleRequest request, CancellationToken cancellationToken = default);
    Task UpdateNotificationRuleAsync(Guid id, UpdateNotificationRuleRequest request, CancellationToken cancellationToken = default);
    Task DeleteNotificationRuleAsync(Guid id, CancellationToken cancellationToken = default);
    Task<TestNotificationRuleResponse> TestNotificationRuleAsync(Guid id, CancellationToken cancellationToken = default);
    Task<List<NotificationEventDescriptorDto>> GetAvailableEventsAsync(CancellationToken cancellationToken = default);
    Task<List<NotificationWebhookPresetDto>> GetWebhookPresetsAsync(CancellationToken cancellationToken = default);
}
