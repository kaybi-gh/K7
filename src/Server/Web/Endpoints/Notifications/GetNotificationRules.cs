using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Features.Notifications.Queries.GetNotificationRules;
using K7.Server.Application.Features.Notifications.Queries.GetNotificationRulesPage;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Notifications;
using K7.Shared.Dtos.Notifications;
using Microsoft.AspNetCore.Mvc;

namespace K7.Server.Web.Endpoints.Notifications;

public class GetNotificationRules : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        string groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/notifications/rules", async (
            [FromServices] ISender sender,
            [FromQuery] Guid? id,
            [FromQuery] bool? isEnabled,
            [FromQuery] string? search,
            [FromQuery] int? pageNumber,
            [FromQuery] int? pageSize,
            HttpResponse response,
            CancellationToken cancellationToken) =>
        {
            if (PagedArray.IsAsked(pageNumber, pageSize))
            {
                var page = await sender.Send(new GetNotificationRulesPageQuery
                {
                    Id = id,
                    IsEnabled = isEnabled,
                    Search = search,
                    PageNumber = pageNumber ?? 1,
                    PageSize = pageSize ?? PagedArray.DefaultPageSize
                }, cancellationToken);
                return PagedArray.Ok(response, page.WithItems([.. page.Items.Select(ToDto)]));
            }

            var rules = await sender.Send(new GetNotificationRulesQuery(), cancellationToken);
            return Results.Ok(rules.Select(ToDto));
        })
        .Produces<IEnumerable<NotificationRuleDto>>()
        .RequireAuthorization(Policies.AdminOnly)
        .WithName(type.Name)
        .WithTags(groupName);
    }

    private static NotificationRuleDto ToDto(NotificationRule rule) => new()
    {
        Id = rule.Id,
        Name = rule.Name,
        IsEnabled = rule.IsEnabled,
        ProviderType = rule.ProviderType.ToString(),
        PayloadFormat = rule.PayloadFormat.ToString(),
        EventTypeNames = rule.EventTypeNames,
        ProviderConfig = rule.ProviderConfig,
        TitleTemplate = rule.TitleTemplate,
        BodyTemplate = rule.BodyTemplate,
        RawJsonTemplate = rule.RawJsonTemplate,
        RuleFilter = rule.RuleFilter?.ToRuleGroupDto(),
        ScheduleWindows = rule.ScheduleWindows.ToDto(),
        CooldownSeconds = rule.CooldownSeconds,
        BatchDebounceSeconds = rule.BatchDebounceSeconds,
        Created = rule.Created,
        LastModified = rule.LastModified
    };
}
