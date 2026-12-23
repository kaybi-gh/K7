using System.Text.Json.Nodes;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.CustomNav;
using K7.Server.Domain.Enums;
using K7.Shared.CustomNav;
using K7.Shared.Dtos;
using K7.Shared.Dtos.CustomNav;
using K7.Shared.Enums;

namespace K7.Server.Application.Features.UserSettings.Queries.GetSettingOverrides;

/// <summary>What differs from the server in a page of cards: the hidden ones, the added ones, the order, what a click opens.</summary>
internal static class CardPageDifferences
{
    /// <param name="named">False for an administrator: what an account added stays private, only its kind is told.</param>
    public static async Task<IReadOnlyList<SettingOverrideDetailDto>> ReadAsync(
        IApplicationDbContext context,
        CardPage page,
        CardPageLayoutDto own,
        CardPageLayoutDto server,
        GeneralPreferencesDto clicks,
        Guid userId,
        bool named,
        CancellationToken cancellationToken)
    {
        var groups = page == CardPage.Explore
            ? await ReadGroupsAsync(context, userId, cancellationToken)
            : [];
        var cards = CardPageCards.Default(page, groups.Select(group => group.Id));
        var mine = CardPageCards.Arrange(own, cards);
        var theirs = CardPageCards.Arrange(server, cards);
        var groupTitles = groups.ToDictionary(group => CardPageCards.Group(group.Id), group => group.Title);

        var details = new List<SettingOverrideDetailDto>();
        var hidden = Hidden(mine);
        var serverHidden = Hidden(theirs);
        if (!hidden.ToHashSet().SetEquals(serverHidden))
            SettingOverrideDetailDto.AddDifference(details, "CardsHidden", Names(hidden), Names(serverHidden));

        var added = Added(mine);
        var serverAdded = Added(theirs);
        if (!added.Select(CustomNavDifferences.Target).SequenceEqual(serverAdded.Select(CustomNavDifferences.Target)))
        {
            var titles = await CustomNavDifferences.ReadTitlesAsync(context, [.. added, .. serverAdded], cancellationToken);
            details.Add(new SettingOverrideDetailDto
            {
                Name = "CardsAdded",
                Value = CustomNavDifferences.Describe(added, titles, named),
                Inherited = CustomNavDifferences.Describe(serverAdded, titles, true)
            });
        }

        var both = Shown(mine).Intersect(Shown(theirs)).ToHashSet();
        var order = Shown(mine).Where(both.Contains).ToList();
        var serverOrder = Shown(theirs).Where(both.Contains).ToList();
        if (!order.SequenceEqual(serverOrder))
            SettingOverrideDetailDto.AddDifference(details, "CardsOrder", Names(order), Names(serverOrder));

        var browsed = groups.Where(group => clicks.ResolveExploreTapAction(group.Id, group.Click) == ExploreTapAction.Browse).ToList();
        var serverBrowsed = groups.Where(group => group.Click == ExploreTapAction.Browse).ToList();
        if (!browsed.SequenceEqual(serverBrowsed))
        {
            SettingOverrideDetailDto.AddDifference(
                details,
                "CardsBrowse",
                SettingOverrideDetailDto.ListOf(browsed.Select(group => group.Title)),
                SettingOverrideDetailDto.ListOf(serverBrowsed.Select(group => group.Title)));
        }

        return details;

        // The pages go by their address: the client has the texts.
        JsonArray Names(IEnumerable<string> keys) =>
            SettingOverrideDetailDto.ListOf(keys.Select(key => groupTitles.GetValueOrDefault(key, key)));
    }

    private static List<string> Hidden(IEnumerable<CardPageEntryDto> entries) =>
        [.. entries.Where(entry => entry.Hidden).Select(entry => entry.Card).OfType<string>()];

    private static List<string> Shown(IEnumerable<CardPageEntryDto> entries) =>
        [.. entries.Where(entry => !entry.Hidden).Select(entry => entry.Card).OfType<string>()];

    private static List<CustomNavItemDto> Added(IEnumerable<CardPageEntryDto> entries) =>
        [.. entries.Select(entry => entry.Item).OfType<CustomNavItemDto>()];

    private static async Task<List<(Guid Id, string Title, ExploreTapAction Click)>> ReadGroupsAsync(
        IApplicationDbContext context,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var ids = await CustomNavAccess.GetAccessibleLibraryGroupIdsAsync(context, userId, cancellationToken);
        var groups = await context.LibraryGroups.AsNoTracking()
            .Where(group => ids.Contains(group.Id))
            .OrderBy(group => group.Title)
            .Select(group => new { group.Id, group.Title, group.ExploreTapAction })
            .ToListAsync(cancellationToken);
        return [.. groups.Select(group => (group.Id, group.Title, group.ExploreTapAction))];
    }
}
