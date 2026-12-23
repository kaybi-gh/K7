using System.Text.Json;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.CustomNav;
using K7.Server.Domain.Settings;
using K7.Shared.CustomNav;
using K7.Shared.Dtos.CustomNav;
using K7.Shared.Enums;

namespace K7.Server.Application.Features.CardPages;

/// <summary>Where the arrangement of each page of cards is stored, and what an account may see of it.</summary>
internal static class CardPageLayouts
{
    public static SettingKey<string> UserKey(CardPage page) =>
        page == CardPage.MySpace ? UserSettingKeys.MySpaceCards : UserSettingKeys.ExploreCards;

    public static SettingKey<string> ServerKey(CardPage page) =>
        page == CardPage.MySpace ? ServerSettingKeys.MySpaceCards : ServerSettingKeys.ExploreCards;

    /// <summary>Null when nothing is stored, or nothing that can be read.</summary>
    public static CardPageLayoutDto? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            return JsonSerializer.Deserialize<CardPageLayoutDto>(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Leaves out the added cards whose target is gone or not open to the account.</summary>
    public static async Task<CardPageLayoutDto> SanitizeAsync(
        IApplicationDbContext context,
        IIdentityService identityService,
        CardPageLayoutDto layout,
        Guid? userId,
        CancellationToken cancellationToken)
    {
        var items = layout.Entries.Select(entry => entry.Item).OfType<CustomNavItemDto>().ToList();
        if (items.Count == 0)
            return layout;

        var allowed = await CustomNavAccess.SanitizeAsync(
            context,
            identityService,
            CustomNavLayoutDto.Disabled() with { Items = items },
            userId,
            cancellationToken);
        var byId = allowed.Items.ToDictionary(item => item.Id);
        return new CardPageLayoutDto
        {
            Entries =
            [
                .. layout.Entries
                    .Where(entry => entry.Item is null || byId.ContainsKey(entry.Item.Id))
                    .Select(entry => entry.Item is { } item ? entry with { Item = byId[item.Id] } : entry)
            ]
        };
    }
}
