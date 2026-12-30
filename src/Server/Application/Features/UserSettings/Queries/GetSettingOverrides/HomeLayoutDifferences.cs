using System.Text.Json.Nodes;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Home;
using K7.Shared.Home;

namespace K7.Server.Application.Features.UserSettings.Queries.GetSettingOverrides;

/// <summary>What differs from the server in the home of an account: rows added, removed, moved or set up otherwise.</summary>
internal static class HomeLayoutDifferences
{
    /// <param name="named">False for an administrator: the names an account gave to its rows stay private.</param>
    public static IReadOnlyList<SettingOverrideDetailDto> List(HomeLayoutDto own, HomeLayoutDto server, bool named)
    {
        var mine = Visible(own);
        var theirs = Visible(server);
        var pairs = mine
            .Select(row => (Mine: row, Theirs: theirs.FirstOrDefault(other => other.Id == row.Id) ?? theirs.FirstOrDefault(other => other.Title == row.Title)))
            .ToList();
        var common = pairs.Where(pair => pair.Theirs is not null).ToList();
        var kept = common.Select(pair => pair.Theirs!).ToHashSet();

        var details = new List<SettingOverrideDetailDto>();
        Add("RowsAdded", Titles(pairs.Where(pair => pair.Theirs is null).Select(pair => pair.Mine)), null);
        Add("RowsRemoved", null, Titles(theirs.Where(row => !kept.Contains(row)), true));
        Add("RowsChanged", Titles(common.Where(pair => !SameRow(pair.Mine, pair.Theirs!)).Select(pair => pair.Mine)), null);

        var order = common.Select(pair => pair.Theirs!).ToList();
        var serverOrder = theirs.Where(kept.Contains).ToList();
        if (!order.SequenceEqual(serverOrder))
            Add("RowsOrder", Titles(order, true), Titles(serverOrder, true));

        SettingOverrideDetailDto.AddDifference(details, "ShowSeeAll", own.ShowSeeAll, server.ShowSeeAll);
        return details;

        void Add(string name, JsonArray? value, JsonArray? inherited)
        {
            if (value is { Count: > 0 } || inherited is { Count: > 0 })
                details.Add(new SettingOverrideDetailDto { Name = name, Value = value, Inherited = inherited });
        }

        JsonArray Titles(IEnumerable<HomeRowConfigDto> rows, bool ofServer = false) =>
            new([.. rows.Select(row => (JsonNode?)(named || ofServer || IsPreset(row.Title)
                ? JsonValue.Create(row.Title)
                : new JsonObject { ["kind"] = "Row" }))]);
    }

    private static List<HomeRowConfigDto> Visible(HomeLayoutDto layout) =>
        [.. layout.Rows.Where(row => row.IsVisible).OrderBy(row => row.Order)];

    private static bool SameRow(HomeRowConfigDto first, HomeRowConfigDto second) =>
        first.Title == second.Title
        && first.DisplayType == second.DisplayType
        && first.AutoAdvanceSeconds == second.AutoAdvanceSeconds
        && first.PageSize == second.PageSize
        && first.ContinueWatching == second.ContinueWatching
        // Continue watching has neither filters nor sort: the editor drops the ones it finds.
        && (first.ContinueWatching
            || (SameList(first.LibraryIds, second.LibraryIds)
                && SameList(first.LibraryGroupIds, second.LibraryGroupIds)
                && SameList(first.MediaTypes, second.MediaTypes)
                && SameList(first.OrderBy, second.OrderBy)));

    private static bool SameList<T>(IReadOnlyList<T>? first, IReadOnlyList<T>? second) =>
        (first ?? []).SequenceEqual(second ?? []);

    private static bool IsPreset(string title) =>
        title is HomeLayoutRowTitles.ContinueWatching
            or HomeLayoutRowTitles.RecommendedForYou
            or HomeLayoutRowTitles.RecommendedVideo
            or HomeLayoutRowTitles.RecommendedMusic
            or HomeLayoutRowTitles.PopularOnServer
            or HomeLayoutRowTitles.TrendingWorldwide
        || HomeLayoutRowTitles.TryParseNewlyAddedIn(title, out _);
}
