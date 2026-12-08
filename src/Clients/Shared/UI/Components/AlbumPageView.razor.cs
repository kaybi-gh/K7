using K7.Clients.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// The frame of the page of an album. It knows nothing of where the album comes from: the page
/// of an album of the catalog and the page of an album the server does not have both fill it,
/// so they look and behave the same and change together.
/// </summary>
public partial class AlbumPageView
{
    private const string FocusTarget =
        "[data-tv-scroll-zone='actions'] [data-initial-focus], [data-tv-scroll-zone='actions'] .focusable";

    private bool _initialFocusApplied;

    [Inject] private ISpatialNavService SpatialNav { get; set; } = default!;

    /// <summary>The album is being read: the page shows its skeleton.</summary>
    [Parameter] public bool Loading { get; set; }

    /// <summary>A class of the page, for what it styles itself.</summary>
    [Parameter] public string? Class { get; set; }

    [Parameter] public string? CoverUrl { get; set; }

    /// <summary>The color of the cover, which washes the page.</summary>
    [Parameter] public string? DominantColor { get; set; }

    /// <summary>What kind of release it is, above the name.</summary>
    [Parameter] public string? TypeLabel { get; set; }

    [Parameter] public string? Title { get; set; }

    /// <summary>The year, after the name where the line of facts is not shown.</summary>
    [Parameter] public int? Year { get; set; }

    /// <summary>Who made the album, under its name.</summary>
    [Parameter] public RenderFragment? Artists { get; set; }

    /// <summary>The line of facts: year, number of tracks, length.</summary>
    [Parameter] public RenderFragment? Facts { get; set; }

    /// <summary>Under the facts: the rating, the genres, a note.</summary>
    [Parameter] public RenderFragment? Details { get; set; }

    /// <summary>The buttons beside the name. The first one that can take the focus gets it.</summary>
    [Parameter] public RenderFragment? Actions { get; set; }

    /// <summary>Under the header: the tracks and what follows them.</summary>
    [Parameter] public RenderFragment? ChildContent { get; set; }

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
