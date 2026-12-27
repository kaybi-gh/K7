using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Helpers;
using K7.Shared.Enums;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// The frame of the pages that show a list under a cover: an album of the catalog or one the
/// server does not have, a playlist, a collection, a season. The header follows the settings of the kind
/// of page (<see cref="SkinClasses.ListPage"/>); the pages only fill it, so they look and behave
/// the same and change together.
/// </summary>
public partial class ListPageView
{
    private const string FocusTarget =
        "[data-tv-scroll-zone='actions'] [data-initial-focus], [data-tv-scroll-zone='actions'] .focusable";

    /// <summary>The titles of the skeleton, of uneven lengths like real ones.</summary>
    private static readonly string[] TitleWidths = ["220px", "150px", "260px", "180px", "120px"];

    private bool _initialFocusApplied;

    [Inject] private ISpatialNavService SpatialNav { get; set; } = default!;
    [Inject] private ThemeService ThemeService { get; set; } = default!;

    [Parameter, EditorRequired] public MediaPageKind Kind { get; set; }

    /// <summary>The page is being read: it shows its skeleton.</summary>
    [Parameter] public bool Loading { get; set; }

    /// <summary>
    /// The list scrolls on its own (a grid with its toolbar) instead of with the page. The
    /// header then gives its room to the list once it scrolls.
    /// </summary>
    [Parameter] public bool OwnScroller { get; set; }

    /// <summary>A class of the page, for what it styles itself.</summary>
    [Parameter] public string? Class { get; set; }

    /// <summary>The cover, drawn in the header and, small, in the reduced bar.</summary>
    [Parameter] public RenderFragment? Cover { get; set; }

    /// <summary>A picture whose blurred colors stand behind the title.</summary>
    [Parameter] public string? ArtUrl { get; set; }

    /// <summary>A real background. It replaces the blurred colors.</summary>
    [Parameter] public string? BackdropUrl { get; set; }

    /// <summary>
    /// The main color of the cover. When the setting asks for the colors of the cover, the page
    /// takes a wash of it, like the page of a movie. Without one (a mosaic), its blurred picture.
    /// </summary>
    [Parameter] public string? DominantColor { get; set; }

    [Parameter] public string? Title { get; set; }

    /// <summary>
    /// What stands in place of the heading, for a title that is also a menu. It holds the h1 of
    /// the page; <see cref="Title"/> still names the reduced bar.
    /// </summary>
    [Parameter] public RenderFragment? TitleContent { get; set; }

    /// <summary>The lines of the skeleton, when those of the page are not the height of a track.</summary>
    [Parameter] public RenderFragment? LoadingContent { get; set; }

    /// <summary>Who made it, under the title.</summary>
    [Parameter] public RenderFragment? Subtitle { get; set; }

    /// <summary>The line of facts: genre, number of tracks, length.</summary>
    [Parameter] public RenderFragment? Facts { get; set; }

    /// <summary>Under the facts: the rating, the rules, a note.</summary>
    [Parameter] public RenderFragment? Details { get; set; }

    /// <summary>The buttons with a label. The first one that can take the focus gets it.</summary>
    [Parameter] public RenderFragment? PrimaryActions { get; set; }

    /// <summary>The icon buttons after them.</summary>
    [Parameter] public RenderFragment? SecondaryActions { get; set; }

    [Parameter] public string? BarSubtitle { get; set; }

    /// <summary>What the reduced bar offers.</summary>
    [Parameter] public RenderFragment? BarActions { get; set; }

    /// <summary>The list and what follows it.</summary>
    [Parameter] public RenderFragment? ChildContent { get; set; }

    private bool HasColor => DominantColorCss.ToCssColor(DominantColor) is not null;

    private bool HasBackdrop => !string.IsNullOrEmpty(BackdropUrl);

    private string SkinClass => SkinClasses.ListPage(ThemeService.Settings, ThemeService.DeviceType, Kind);

    private string ShellClass => $"list-page-shell list-page-shell--{Kind.ToString().ToLowerInvariant()}";

    protected override void OnParametersSet()
    {
        if (Loading)
            _initialFocusApplied = false;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (Loading || _initialFocusApplied)
            return;

        _initialFocusApplied = true;
        try
        {
            await SpatialNav.FocusFirstAsync(FocusTarget);
        }
        catch (Exception ex) when (ex is InvalidOperationException or JSException or JSDisconnectedException)
        {
        }
    }
}
