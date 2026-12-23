using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Pages;
using K7.Clients.Shared.UI.Pages.MySpace;
using K7.Shared.Constants;
using K7.Shared.CustomNav;
using K7.Shared.Enums;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>Look and texts of a card K7 puts on a page, apart from the library groups.</summary>
public sealed record CardPageCard(string Key, Type Texts, string TitleKey, string Icon, string GradientStart, string IconColor)
{
    public string DescriptionKey => $"{TitleKey}Desc";
}

/// <summary>
/// The cards of the pages an account can arrange: the pages and their settings show the same.
/// </summary>
public static class CardPageCatalog
{
    private static readonly Dictionary<string, CardPageCard> _cards = new CardPageCard[]
    {
        // Titles the server does not have yet: drawn in the accent of the theme so it does not
        // read as one more library group.
        new(CardPageCards.Discover, typeof(ExplorePage), "Discover", "compass", "var(--color-accent)", "color-mix(in srgb, var(--color-accent) 60%, transparent)"),
        new(CardPageCards.Users, typeof(ExplorePage), "OtherUsers", "users", "rgba(60,40,80,0.85)", "rgba(120,80,160,0.6)"),

        new(CardPageCards.Playlists, typeof(MySpacePage), "Playlists", "queue", "rgba(80,20,80,0.85)", "rgba(120,40,120,0.6)"),
        new(CardPageCards.Collections, typeof(MySpacePage), "Collections", "bookmark-simple", "rgba(20,60,80,0.85)", "rgba(30,80,120,0.6)"),
        new(CardPageCards.Stats, typeof(MySpacePage), "Stats", "chart-bar", "rgba(20,80,40,0.85)", "rgba(30,120,60,0.6)"),
        new(CardPageCards.Retrospective, typeof(MySpacePage), "Retrospective", "presentation-chart", "rgba(30,40,90,0.85)", "rgba(60,80,170,0.6)"),
        new(CardPageCards.HitParade, typeof(MySpacePage), "HitParade", "trophy", "rgba(90,30,70,0.85)", "rgba(160,50,110,0.6)"),
        new(CardPageCards.History, typeof(MySpacePage), "History", "clock-counter-clockwise", "rgba(80,50,20,0.85)", "rgba(140,90,30,0.6)"),
        new(CardPageCards.Reviews, typeof(MySpacePage), "Reviews", "chat-circle-text", "rgba(80,60,20,0.85)", "rgba(160,120,40,0.6)"),
        new(CardPageCards.Shares, typeof(MySpacePage), "Shares", "share-network", "rgba(20,70,70,0.85)", "rgba(30,130,130,0.6)"),
        new(CardPageCards.Downloads, typeof(MySpacePage), "Downloads", "download-simple", "rgba(20,20,80,0.85)", "rgba(40,40,140,0.6)")
    }.ToDictionary(card => card.Key);

    public static CardPageCard? Find(string? key) => key is null ? null : _cards.GetValueOrDefault(key);

    /// <summary>Sub-page of the Navigation settings that arranges the page.</summary>
    public static string Section(CardPage page) =>
        page == CardPage.MySpace ? NavigationSettingsSections.MySpace : NavigationSettingsSections.Explore;

    public static string SettingName(CardPage page) =>
        page == CardPage.MySpace ? InterfaceSettingNames.MySpace : InterfaceSettingNames.Explore;

    public static string PreferenceKey(CardPage page) =>
        page == CardPage.MySpace ? UserPreferenceKeys.MySpaceCards : UserPreferenceKeys.ExploreCards;
}
