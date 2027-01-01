using System.Reflection;
using K7.Clients.Shared.UI;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.DesignSystem;

public sealed record DesignSection(string Id, string Title, params string[] Components);

public sealed record DesignPage(
    string Href,
    string Title,
    string Icon,
    string Summary,
    bool MatchAll,
    bool Wide,
    params DesignSection[] Sections);

public static class DesignCatalog
{
    public static IReadOnlyList<DesignPage> Pages { get; } =
    [
        new("/", "Overview", Phosphor.House, "Catalog map and anything still missing.", true, false),
        new("/branding", "Branding", K7Brand.Symbol, "Symbol, logo, color variants, splash animation.", false, false,
            new DesignSection("symbol", "Symbol"),
            new DesignSection("logo", "Logo"),
            new DesignSection("app-manifests", "App manifests"),
            new DesignSection("splash", "Splash")),
        new("/tokens", "Tokens", Phosphor.Palette, "Colors, typography, spacing, shadows.", false, false,
            new DesignSection("brand-colors", "Brand colors"),
            new DesignSection("semantic-colors", "Semantic colors"),
            new DesignSection("surface-colors", "Surface colors"),
            new DesignSection("text-colors", "Text colors"),
            new DesignSection("typography", "Typography"),
            new DesignSection("radius", "Radius")),
        new("/components", "Components", Phosphor.SquaresFour, "Buttons, icons, feedback, and surfaces.", false, false,
            new DesignSection("k7-alert", "K7Alert", "K7Alert"),
            new DesignSection("k7-button", "K7Button", "K7Button"),
            new DesignSection("k7-button-group", "K7ButtonGroup", "K7ButtonGroup`1"),
            new DesignSection("k7-chip", "K7Chip", "K7Chip"),
            new DesignSection("k7-icon", "K7Icon", "K7Icon"),
            new DesignSection("k7-picture-choice", "K7PictureChoice", "K7PictureChoice`1"),
            new DesignSection("k7-avatar", "K7Avatar", "K7Avatar"),
            new DesignSection("k7-avatar-group", "K7AvatarGroup", "K7AvatarGroup"),
            new DesignSection("k7-divider", "K7Divider", "K7Divider"),
            new DesignSection("k7-empty-state", "K7EmptyState", "K7EmptyState"),
            new DesignSection("k7-progress-bar", "K7ProgressBar", "K7ProgressBar"),
            new DesignSection("k7-skeleton", "K7Skeleton", "K7Skeleton"),
            new DesignSection("k7-list-skeleton", "K7ListSkeleton", "K7ListSkeleton"),
            new DesignSection("k7-spinner", "K7Spinner", "K7Spinner"),
            new DesignSection("k7-fab-button", "K7FabButton", "K7FabButton"),
            new DesignSection("k7-icon-button", "K7IconButton", "K7IconButton"),
            new DesignSection("k7-icon-toggle", "K7IconToggleButton", "K7IconToggleButton"),
            new DesignSection("k7-back-button", "K7BackButton", "K7BackButton"),
            new DesignSection("k7-paper", "K7Paper", "K7Paper"),
            new DesignSection("k7-image", "K7Image", "K7Image"),
            new DesignSection("k7-tabs", "K7Tabs", "K7Tabs`1"),
            new DesignSection("k7-result-count", "K7ResultCount", "K7ResultCount"),
            new DesignSection("k7-dialog-stepper", "K7DialogStepper", "K7DialogStepper"),
            new DesignSection("k7-story", "K7Story", "K7Story"),
            new DesignSection("shell-hosts", "Hosts", "K7DialogHost", "K7SnackbarHost", "K7DialogErrorBoundary", "K7ErrorBoundary")),
        new("/forms", "Forms", Phosphor.Textbox, "Fields, pickers, and rule editing.", false, true,
            new DesignSection("k7-textfield", "K7TextField", "K7TextField`1"),
            new DesignSection("k7-select", "K7Select", "K7Select`1", "K7SelectItem`1"),
            new DesignSection("k7-search-select", "K7SearchSelect", "K7SearchSelect"),
            new DesignSection("k7-date-range-picker", "K7DateRangePicker", "K7DateRangePicker"),
            new DesignSection("k7-slider", "K7Slider", "K7Slider`1"),
            new DesignSection("k7-switch", "K7Switch", "K7Switch"),
            new DesignSection("k7-number-stepper", "K7NumberStepper", "K7NumberStepper"),
            new DesignSection("k7-language-select", "K7LanguageSelect", "K7LanguageSelect"),
            new DesignSection("k7-color-picker", "K7ColorPicker", "K7ColorPicker"),
            new DesignSection("k7-emoji-picker", "K7EmojiPicker", "K7EmojiPicker"),
            new DesignSection("k7-icon-picker", "K7IconPicker", "K7IconPicker"),
            new DesignSection("k7-byte-size-select", "K7ByteSizeSelect", "K7ByteSizeSelect"),
            new DesignSection("k7-preset-int-select", "K7PresetIntSelect", "K7PresetIntSelect"),
            new DesignSection("k7-visibility-scope", "K7VisibilityScopeSelect", "K7VisibilityScopeSelect"),
            new DesignSection("k7-image-upload", "K7ImageUploadButton", "K7ImageUploadButton"),
            new DesignSection("k7-rule-editor", "K7RuleEditor", "K7RuleEditor")),
        new("/settings", "Settings", Phosphor.Sliders, "Settings rows, themes, and the split shell.", false, true,
            new DesignSection("k7-save-indicator", "K7SaveIndicator", "K7SaveIndicator", "K7SettingsActionBar"),
            new DesignSection("k7-entity-row", "K7EntityRow", "K7EntityRow", "K7SheetAction"),
            new DesignSection("k7-hint-link", "K7HintLink", "K7HintLink"),
            new DesignSection("k7-setting-row", "K7SettingRow", "K7SettingRow", "K7SettingBlock", "K7AdvancedSettings"),
            new DesignSection("k7-option-list", "K7OptionList", "K7OptionList`1"),
            new DesignSection("k7-theme-picker", "K7ThemePicker", "K7ThemePicker"),
            new DesignSection("k7-settings-split", "K7SettingsSplit", "K7SettingsSplit", "K7SettingsNavItem"),
            new DesignSection("appearance-panel", "Appearance"),
            new DesignSection("custom-themes", "Custom themes")),
        new("/collections", "Collections", Phosphor.ListBullets, "Lists, tables, menus, and virtual scrolling.", false, true,
            new DesignSection("k7-checkbox-list", "K7CheckboxList", "K7CheckboxList`1"),
            new DesignSection("k7-sortable-list", "K7SortableList", "K7SortableList`1"),
            new DesignSection("k7-grouped-list", "K7GroupedList", "K7GroupedList`1"),
            new DesignSection("k7-expansion", "K7ExpansionPanel", "K7ExpansionPanel"),
            new DesignSection("k7-table", "K7Table", "K7Table`1"),
            new DesignSection("k7-menu", "K7Menu", "K7Menu", "K7MenuSection", "K7MenuItem", "K7SubMenu", "K7MenuAction"),
            new DesignSection("k7-filter-menu", "K7FilterMenu", "K7FilterMenu", "K7FilterMenuRoot", "K7FilterMenuSection", "K7FilterMenuPick", "K7FilterMenuGroup", "K7FilterMenuNav", "K7FilterMenuBack"),
            new DesignSection("k7-data-table", "K7DataTable", "K7DataTable`1", "K7DataColumn`1"),
            new DesignSection("k7-virtual-list", "K7VirtualList", "K7VirtualList`1"),
            new DesignSection("k7-entity-virtual-list", "K7EntityVirtualList", "K7EntityVirtualList`1"),
            new DesignSection("k7-paged-entity-list", "K7PagedEntityList", "K7PagedEntityList`1", "K7ListFilterBar"),
            new DesignSection("k7-virtual-grid", "K7VirtualGrid", "K7VirtualGrid`1"),
            new DesignSection("k7-cover-mosaic", "K7CoverMosaic", "K7CoverMosaic"),
            new DesignSection("k7-back-to-top", "K7BackToTop", "K7BackToTop"),
            new DesignSection("k7-jump-index", "K7JumpIndex", "K7JumpIndex"),
            new DesignSection("k7-bar-chart", "K7BarChart", "K7BarChart"),
            new DesignSection("k7-area-chart", "K7AreaChart", "K7AreaChart"),
            new DesignSection("k7-share-bar", "K7ShareBar", "K7ShareBar"),
            new DesignSection("taste-domain-card", "TasteDomainCard", "TasteDomainCard"),
            new DesignSection("stats-lists", "Statistics lists", "StatsSection", "StatsTopList", "StatsBarList", "StatsCoverGrid"),
            new DesignSection("watch-stats-report", "WatchStatsReport", "WatchStatsReport"),
            new DesignSection("discovery-stats-section", "DiscoveryStatsSection", "DiscoveryStatsSection")),
        new("/media", "Media", Phosphor.FilmStrip, "Cards, heroes, browse, and media-page chrome.", false, true,
            new DesignSection("k7-category-card", "K7CategoryCard", "K7CategoryCard"),
            new DesignSection("media-card", "MediaCard"),
            new DesignSection("card-style", "Card style"),
            new DesignSection("carousel", "Carousel"),
            new DesignSection("home-rows", "Home rows"),
            new DesignSection("media-hero", "Media hero"),
            new DesignSection("media-sections", "Media sections"),
            new DesignSection("people", "People"),
            new DesignSection("episode-list-item", "Episodes"),
            new DesignSection("rating-stars", "Rating"),
            new DesignSection("media-review-card", "Reviews", "MediaReviewCard"),
            new DesignSection("browse-view", "Browse"),
            new DesignSection("share-media-view", "Share"),
            new DesignSection("discovery", "Outside the catalog"),
            new DesignSection("custom-nav-preview", "Navigation sketch"),
            new DesignSection("skin-preview", "Skin sketch")),
        new("/players", "Players", Phosphor.PlayCircle, "Audio, video, remote control, and lyrics.", false, true,
            new DesignSection("demo-playlist", "Demo playlist"),
            new DesignSection("seek-bar", "SeekBar"),
            new DesignSection("mini-music-player", "MiniMusicPlayer"),
            new DesignSection("player-skins", "Player skins"),
            new DesignSection("audio-player", "FullScreenMusicPlayer"),
            new DesignSection("music-player-queue", "MusicPlayerQueue"),
            new DesignSection("video-player", "VideoPlayer"),
            new DesignSection("playback-settings", "Playback settings"),
            new DesignSection("remote-control", "Remote control"),
            new DesignSection("play-on-device", "Play on device"),
            new DesignSection("track-context-menu", "TrackContextMenu"),
            new DesignSection("synced-lyrics", "Synced lyrics"),
            new DesignSection("next-episode", "Next episode"),
            new DesignSection("sync-reactions", "Sync reactions")),
        new("/layout", "Layout", Phosphor.AppWindow, "Shell, sidebar, mobile footer, and breakpoints.", false, false,
            new DesignSection("desktop", "Desktop"),
            new DesignSection("sidebar-pages", "Sidebar pages"),
            new DesignSection("mobile", "Mobile"),
            new DesignSection("breakpoints", "Breakpoints"),
            new DesignSection("css-vars", "CSS variables")),
        new("/dialogs", "Dialogs", Phosphor.ChatCircle, "Every dialog, grouped by job.", false, false,
            new DesignSection("prompts", "Prompts", "K7MessageBoxDialog"),
            new DesignSection("account", "Account"),
            new DesignSection("libraries", "Libraries"),
            new DesignSection("collections", "Playlists"),
            new DesignSection("playback", "Playback"),
            new DesignSection("sharing", "Sharing"),
            new DesignSection("users", "Users"),
            new DesignSection("destinations", "Request destinations", "LibraryDestinationList", "LibraryDestinationDialog"),
            new DesignSection("sync-play", "Sync play"),
            new DesignSection("pickers", "Pickers", "K7IconPickerDialog", "K7EmojiPickerDialog", "K7CoverPickerDialog"))
    ];

    public static IReadOnlyList<string> MissingComponents()
    {
        var demoed = Pages
            .SelectMany(page => page.Sections)
            .SelectMany(section => section.Components)
            .ToHashSet(StringComparer.Ordinal);

        var assembly = typeof(K7.Clients.Shared.UI.Components.K7Button).Assembly;
        return assembly.GetTypes()
            .Where(type => type.IsClass && !type.IsAbstract && typeof(IComponent).IsAssignableFrom(type))
            .Where(type => type.Name.StartsWith("K7", StringComparison.Ordinal))
            .Select(type => type.Name)
            .Except(demoed, StringComparer.Ordinal)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();
    }
}
