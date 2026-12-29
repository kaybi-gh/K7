using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Pages;
using K7.Clients.Shared.UI.Pages.MySpace;
using K7.Shared.Constants;
using K7.Shared.CustomNav;
using K7.Shared.Enums;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>
/// Look and texts of a card K7 puts on a page, apart from the library groups. <paramref name="Tone"/>
/// is the color of its icon, or of the whole card when <see cref="IsCover"/>.
/// </summary>
public sealed record CardPageCard(string Key, Type Texts, string TitleKey, string Icon, string Tone)
{
    public string DescriptionKey => $"{TitleKey}Desc";

    /// <summary>Drawn like a library, not as a line.</summary>
    public bool IsCover => Key == CardPageCards.Discover;
}

/// <summary>
/// The cards of the pages an account can arrange: the pages and their settings show the same.
/// </summary>
public static class CardPageCatalog
{
    private static readonly Dictionary<string, CardPageCard> _cards = new CardPageCard[]
    {
        // The only page that shows titles the server does not have: it weighs as much as a library.
        new(CardPageCards.Discover, typeof(ExplorePage), "Discover", "compass", "#65364d"),
        new(CardPageCards.Users, typeof(ExplorePage), "OtherUsers", "users", "#3a322a"),

        // One color per use: lists, activity, and the others apart.
        new(CardPageCards.Playlists, typeof(MySpacePage), "Playlists", "queue", "#4c2d19"),
        new(CardPageCards.Collections, typeof(MySpacePage), "Collections", "bookmark-simple", "#4c2d19"),
        new(CardPageCards.Stats, typeof(MySpacePage), "Stats", "chart-bar", "#1e3751"),
        new(CardPageCards.Retrospective, typeof(MySpacePage), "Retrospective", "presentation-chart", "#1e3751"),
        new(CardPageCards.HitParade, typeof(MySpacePage), "HitParade", "trophy", "#403410"),
        new(CardPageCards.History, typeof(MySpacePage), "History", "clock-counter-clockwise", "#1e3751"),
        new(CardPageCards.Reviews, typeof(MySpacePage), "Reviews", "chat-circle-text", "#3a2f4d"),
        new(CardPageCards.Shares, typeof(MySpacePage), "Shares", "share-network", "#4e2929"),
        new(CardPageCards.Downloads, typeof(MySpacePage), "Downloads", "download-simple", "#1f3d26")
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
