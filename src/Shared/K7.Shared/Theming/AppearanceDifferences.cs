using System.Text.Json.Nodes;
using K7.Shared.Dtos;
using K7.Shared.Enums;

namespace K7.Shared.Theming;

/// <summary>
/// What differs from the server in the pages of the appearance an account made its own. Names
/// and values are the ones of the settings on their page, without their texts.
/// </summary>
internal static class AppearanceDifferences
{
    /// <summary>
    /// The set shared by every device, then the types of device that differ in another way.
    /// </summary>
    public static List<SettingOverrideDetailDto> List(
        AppearancePreferencesDto preferences,
        ServerSkinsDto? serverSkins,
        Func<AppearanceSettingsDto, bool> owns,
        Func<AppearanceSettingsDto, AppearanceSettingsDto, string[], List<SettingOverrideDetailDto>> compare)
    {
        var server = serverSkins ?? new ServerSkinsDto();
        var shared = owns(preferences.Default) ? compare(preferences.Default, server.Default, []) : [];
        var details = new List<SettingOverrideDetailDto>(shared);
        foreach (var (device, set) in preferences.DeviceOverrides.Where(pair => owns(pair.Value)))
        {
            var own = compare(set, server.Resolve(device), [device.ToString()]);
            if (!Same(own, shared))
                details.AddRange(own);
        }

        return details;
    }

    public static List<SettingOverrideDetailDto> MediaPages(AppearanceSettingsDto own, AppearanceSettingsDto server, string[] scopes)
    {
        var details = new List<SettingOverrideDetailDto>();
        foreach (var kind in Enum.GetValues<MediaPageKind>().Where(kind => kind is not MediaPageKind.Season))
        {
            string[] where = [.. scopes, kind.ToString()];
            if (MediaPageSkinDto.StandsAlone(kind))
                AddListPage(own.PageSkin(kind), server.PageSkin(kind), where);
            else
                AddPage(kind, own.PageSkin(kind), server.PageSkin(kind), where);
        }

        SettingOverrideDetailDto.AddDifference(details, "SeasonPage", Season(own), Season(server), scopes);
        return details;

        void AddPage(MediaPageKind kind, MediaPageSkinDto mine, MediaPageSkinDto theirs, string[] where)
        {
            SettingOverrideDetailDto.AddDifference(details, "MediaPageHero", mine.Hero.ToString(), theirs.Hero.ToString(), where);
            SettingOverrideDetailDto.AddDifference(details, "MediaPageHeroSize", mine.HeroSize.ToString(), theirs.HeroSize.ToString(), where);
            if (MediaPageSkinDto.HasPoster(kind))
                SettingOverrideDetailDto.AddDifference(details, "MediaPagePoster", mine.Poster, theirs.Poster, where);
            SettingOverrideDetailDto.AddDifference(details, "MediaPageRows", Rows(kind, mine.Shows), Rows(kind, theirs.Shows), where);
            SettingOverrideDetailDto.AddDifference(details, "MediaPageGridRows", Rows(kind, mine.IsGrid), Rows(kind, theirs.IsGrid), where);
            SettingOverrideDetailDto.AddDifference(details, "MediaPageGridMore", mine.GridMore, theirs.GridMore, where);
        }

        static JsonArray Rows(MediaPageKind kind, Func<MediaPageRows, bool> picked) =>
            SettingOverrideDetailDto.ListOf(MediaPageSkinDto.RowsOf(kind).Where(picked).Select(row => row.ToString()));

        void AddListPage(MediaPageSkinDto mine, MediaPageSkinDto theirs, string[] where)
        {
            SettingOverrideDetailDto.AddDifference(details, "MediaPageHero", mine.Hero.ToString(), theirs.Hero.ToString(), where);
            SettingOverrideDetailDto.AddDifference(details, "MediaPageBackground", mine.Background.ToString(), theirs.Background.ToString(), where);
            SettingOverrideDetailDto.AddDifference(details, "MediaPageView", mine.View.ToString(), theirs.View.ToString(), where);
        }

        // The automatic layout is the list, as its page shows it.
        static string Season(AppearanceSettingsDto set) =>
            (set.SeasonPage == SeasonPageLayout.Auto ? SeasonPageLayout.List : set.SeasonPage).ToString();
    }

    public static List<SettingOverrideDetailDto> MusicPlayer(AppearanceSettingsDto own, AppearanceSettingsDto server, string[] scopes)
    {
        var details = new List<SettingOverrideDetailDto>();
        SettingOverrideDetailDto.AddDifference(details, "AudioBackground", own.AudioBackground.ToString(), server.AudioBackground.ToString(), scopes);
        SettingOverrideDetailDto.AddDifference(details, "AudioLayout", AudioPlayerChoices.Layout(own).ToString(), AudioPlayerChoices.Layout(server).ToString(), scopes);
        // Side by side everywhere but on phones, where the title still moves.
        if (AudioPlayerChoices.Layout(own) == AudioPlayerChoices.Layout(server))
            SettingOverrideDetailDto.AddDifference(details, "AudioTitle", own.AudioTitle.ToString(), server.AudioTitle.ToString(), scopes);
        SettingOverrideDetailDto.AddDifference(details, "AudioArtwork", AudioPlayerChoices.Cover(own).ToString(), AudioPlayerChoices.Cover(server).ToString(), scopes);
        SettingOverrideDetailDto.AddDifference(details, "AudioProgress", AudioPlayerChoices.Progress(own).ToString(), AudioPlayerChoices.Progress(server).ToString(), scopes);
        SettingOverrideDetailDto.AddDifference(details, "AudioAccent", Accent(own.AudioAccent, own.AudioAccentColor), Accent(server.AudioAccent, server.AudioAccentColor), scopes);
        SettingOverrideDetailDto.AddDifference(details, "MiniPlayer", MiniPlayer(own), MiniPlayer(server), scopes);
        return details;

        static string MiniPlayer(AppearanceSettingsDto set) =>
            set.MiniPlayer == MiniPlayerPlacement.Auto ? "Bar" : set.MiniPlayer.ToString();
    }

    // A picked color says more than the fact that there is one.
    private static string Accent(PlayerAccent accent, string? color) =>
        accent is PlayerAccent.Custom && color is not null ? color : accent.ToString();

    public static List<SettingOverrideDetailDto> VideoPlayer(AppearanceSettingsDto own, AppearanceSettingsDto server, string[] scopes)
    {
        var details = new List<SettingOverrideDetailDto>();
        SettingOverrideDetailDto.AddDifference(details, "VideoControls", own.VideoControls.ToString(), server.VideoControls.ToString(), scopes);
        SettingOverrideDetailDto.AddDifference(details, "VideoCenterControls", own.VideoCenterControls, server.VideoCenterControls, scopes);
        SettingOverrideDetailDto.AddDifference(details, "VideoPoster", own.VideoPoster, server.VideoPoster, scopes);
        SettingOverrideDetailDto.AddDifference(details, "VideoLogo", own.VideoLogo, server.VideoLogo, scopes);
        SettingOverrideDetailDto.AddDifference(details, "VideoAccent", Accent(own.VideoAccent, own.VideoAccentColor), Accent(server.VideoAccent, server.VideoAccentColor), scopes);
        return details;
    }

    public static List<SettingOverrideDetailDto> Cards(MediaCardPreferencesDto own, MediaCardPreferencesDto server)
    {
        var details = new List<SettingOverrideDetailDto>();
        AddStyle(own.Default, server.Default, []);
        foreach (var group in own.Overrides.Keys.Union(server.Overrides.Keys).Order())
            AddStyle(own.Resolve(group), server.Resolve(group), [group.ToString()]);

        return details;

        void AddStyle(MediaCardStyleDto mine, MediaCardStyleDto theirs, string[] where)
        {
            SettingOverrideDetailDto.AddDifference(details, "ShowTitle", mine.ShowTitle, theirs.ShowTitle, where);
            SettingOverrideDetailDto.AddDifference(details, "ShowSubtitle", mine.ShowSubtitle, theirs.ShowSubtitle, where);
            SettingOverrideDetailDto.AddDifference(details, "Details", Fields(mine), Fields(theirs), where);
            SettingOverrideDetailDto.AddDifference(details, "Placement", mine.DetailsPlacement.ToString(), theirs.DetailsPlacement.ToString(), where);
            SettingOverrideDetailDto.AddDifference(details, "Hover", mine.Hover.ToString(), theirs.Hover.ToString(), where);
        }

        static System.Text.Json.Nodes.JsonArray Fields(MediaCardStyleDto style) =>
            SettingOverrideDetailDto.ListOf(style.Details.Order().Select(field => field.ToString()));
    }

    private static bool Same(List<SettingOverrideDetailDto> first, List<SettingOverrideDetailDto> second) =>
        first.Count == second.Count && first.Zip(second).All(pair =>
            pair.First.Name == pair.Second.Name
            && pair.First.Scopes.Skip(1).SequenceEqual(pair.Second.Scopes)
            && System.Text.Json.Nodes.JsonNode.DeepEquals(pair.First.Value, pair.Second.Value)
            && System.Text.Json.Nodes.JsonNode.DeepEquals(pair.First.Inherited, pair.Second.Inherited));
}
