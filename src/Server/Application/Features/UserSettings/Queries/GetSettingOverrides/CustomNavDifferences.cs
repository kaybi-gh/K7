using System.Text.Json.Nodes;
using K7.Server.Application.Common.Interfaces;
using K7.Shared.Dtos;
using K7.Shared.Dtos.CustomNav;
using K7.Shared.Enums;

namespace K7.Server.Application.Features.UserSettings.Queries.GetSettingOverrides;

/// <summary>What differs from the server in the custom navigation of an account.</summary>
internal static class CustomNavDifferences
{
    /// <param name="named">
    /// False for an administrator: collections, playlists and the names an account gave stay
    /// private, only their kind is told.
    /// </param>
    public static async Task<IReadOnlyList<SettingOverrideDetailDto>> ReadAsync(
        IApplicationDbContext context,
        CustomNavLayoutDto own,
        CustomNavLayoutDto server,
        bool named,
        CancellationToken cancellationToken)
    {
        var details = new List<SettingOverrideDetailDto>();
        SettingOverrideDetailDto.AddDifference(details, "Enabled", own.Enabled, server.Enabled);
        if (!own.Items.Select(Target).SequenceEqual(server.Items.Select(Target)))
        {
            var titles = await ReadTitlesAsync(context, [.. own.Items, .. server.Items], cancellationToken);
            details.Add(new SettingOverrideDetailDto
            {
                Name = "Items",
                Value = Describe(own.Items, titles, named),
                Inherited = Describe(server.Items, titles, true)
            });
        }

        SettingOverrideDetailDto.AddDifference(details, "Placement", own.Placement.ToString(), server.Placement.ToString());
        SettingOverrideDetailDto.AddDifference(details, "ShowOn", Pages(own), Pages(server));
        SettingOverrideDetailDto.AddDifference(details, "Devices", Devices(own), Devices(server));
        if (own.Placement == CustomNavPlacement.Bar || server.Placement == CustomNavPlacement.Bar)
            SettingOverrideDetailDto.AddDifference(details, "BarShowIcons", own.BarShowIcons, server.BarShowIcons);
        if (named)
            SettingOverrideDetailDto.AddDifference(details, "FeedRowTitle", Text(own.FeedRowTitle), Text(server.FeedRowTitle));

        return details;
    }

    private static object Target(CustomNavItemDto item) =>
        (item.Kind, item.Title, item.LibraryGroupId, item.BrowseQuery, item.Route, item.TargetId);

    private static JsonNode? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : JsonValue.Create(value);

    private static JsonArray Pages(CustomNavLayoutDto layout) => layout.Placement == CustomNavPlacement.Bar
        ? Chosen(
            ("Home", layout.ShowBarOnHome),
            ("Explore", layout.ShowBarOnExplore),
            ("MySpace", layout.ShowBarOnMySpace),
            ("Settings", layout.ShowBarOnSettings),
            ("Media", layout.ShowBarOnMedia))
        : Chosen(("Home", layout.ShowRowOnHome), ("ExploreFeeds", layout.ShowRowOnExploreFeeds));

    private static JsonArray Devices(CustomNavLayoutDto layout) => Chosen(
        ("Desktop", layout.ShowOnDesktop), ("Phone", layout.ShowOnPhone), ("Tv", layout.ShowOnTv));

    private static JsonArray Chosen(params (string Name, bool Shown)[] places) =>
        SettingOverrideDetailDto.ListOf(places.Where(place => place.Shown).Select(place => place.Name));

    private static async Task<Dictionary<Guid, string>> ReadTitlesAsync(
        IApplicationDbContext context,
        IReadOnlyCollection<CustomNavItemDto> items,
        CancellationToken cancellationToken)
    {
        var groupIds = items.Select(item => item.LibraryGroupId).OfType<Guid>().ToList();
        var targetIds = items.Select(item => item.TargetId).OfType<Guid>().ToList();
        var titles = new Dictionary<Guid, string>();
        if (groupIds.Count > 0)
        {
            foreach (var group in await context.LibraryGroups.AsNoTracking().Where(g => groupIds.Contains(g.Id)).Select(g => new { g.Id, g.Title }).ToListAsync(cancellationToken))
                titles[group.Id] = group.Title;
        }

        if (targetIds.Count > 0)
        {
            foreach (var collection in await context.Collections.AsNoTracking().Where(c => targetIds.Contains(c.Id)).Select(c => new { c.Id, c.Title }).ToListAsync(cancellationToken))
                titles[collection.Id] = collection.Title;
            foreach (var playlist in await context.Playlists.AsNoTracking().Where(p => targetIds.Contains(p.Id)).Select(p => new { p.Id, p.Title }).ToListAsync(cancellationToken))
                titles[playlist.Id] = playlist.Title;
        }

        return titles;
    }

    // Pages of the app go by their address and nameless entries by their kind: the client has the texts.
    private static JsonArray Describe(IEnumerable<CustomNavItemDto> items, Dictionary<Guid, string> titles, bool named) =>
        new([.. items.Select(item => (JsonNode?)Describe(item, titles, named))]);

    private static JsonNode Describe(CustomNavItemDto item, Dictionary<Guid, string> titles, bool named)
    {
        if (named && !string.IsNullOrWhiteSpace(item.Title))
            return JsonValue.Create(item.Title)!;

        if (item.Kind is CustomNavItemKind.AppRoute or CustomNavItemKind.AdminRoute && item.Route is { } route)
            return JsonValue.Create(route)!;

        if (item.LibraryGroupId is { } groupId && titles.TryGetValue(groupId, out var group))
            return JsonValue.Create(group)!;

        if (named && item.TargetId is { } targetId && titles.TryGetValue(targetId, out var target))
            return JsonValue.Create(target)!;

        return new JsonObject { ["kind"] = item.Kind == CustomNavItemKind.DynamicPlaylist ? "Playlist" : item.Kind.ToString() };
    }
}
