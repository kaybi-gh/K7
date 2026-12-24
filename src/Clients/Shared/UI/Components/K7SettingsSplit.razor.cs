using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// Settings page split into an index and one sub-page at a time. Wide screens show both side by
/// side. Narrow screens and TV behave like a menu: the index alone, then the sub-page as its own
/// screen (page header hidden, back link on top) once <see cref="DetailOpen"/> is set, so no
/// screen needs a long vertical scroll.
/// </summary>
public partial class K7SettingsSplit
{
    /// <summary>Page header. Hidden while a sub-page is open on narrow screens and TV.</summary>
    [Parameter] public RenderFragment? Header { get; set; }

    /// <summary>Index entries, usually <see cref="K7SettingsNavItem"/>.</summary>
    [Parameter, EditorRequired] public RenderFragment? Index { get; set; }

    /// <summary>Content of the current sub-page.</summary>
    [Parameter, EditorRequired] public RenderFragment? Detail { get; set; }

    /// <summary>
    /// Second group of settings of the current sub-page, in its own panel under
    /// <see cref="Detail"/>, titled <see cref="ExtraTitle"/>: for settings that sit on the same
    /// sub-page but are about something else.
    /// </summary>
    [Parameter] public RenderFragment? Extra { get; set; }

    [Parameter] public string ExtraTitle { get; set; } = "";

    /// <summary>
    /// Shows <see cref="Extra"/> above <see cref="Detail"/> instead of under it: for a setting
    /// that comes first in reading order (the language before the look).
    /// </summary>
    [Parameter] public bool ExtraFirst { get; set; }

    private bool ExtraLeads => Extra is not null && ExtraFirst;

    /// <summary>
    /// More groups of the current sub-page, each in its own panel right under
    /// <see cref="Detail"/>: for a sub-page whose settings read better split in parts (one per
    /// kind of media, for instance) than as one long list.
    /// </summary>
    [Parameter] public IReadOnlyList<SettingsPanel> Panels { get; set; } = [];

    /// <summary>Actions under the index that apply to the whole page, e.g. reset to defaults.</summary>
    [Parameter] public RenderFragment? Footer { get; set; }

    /// <summary>Name of the index, used for the back link and as the navigation label.</summary>
    [Parameter, EditorRequired] public string IndexLabel { get; set; } = "";

    [Parameter, EditorRequired] public string DetailTitle { get; set; } = "";

    /// <summary>Actions on the sub-page title row, such as a link to the matching page.</summary>
    [Parameter] public RenderFragment? DetailActions { get; set; }

    /// <summary>Address of the index alone, target of the back link.</summary>
    [Parameter, EditorRequired] public string BackHref { get; set; } = "";

    /// <summary>
    /// True when the user picked a sub-page. False shows the index alone on narrow screens and
    /// TV, while wide screens still show <see cref="Detail"/> as the default sub-page.
    /// </summary>
    [Parameter] public bool DetailOpen { get; set; }

    /// <summary>Save indicator shown beside <see cref="Footer"/> on pages that save on change.</summary>
    [Parameter] public SettingsSaveState SaveState { get; set; }

    /// <summary>
    /// Gives the index more room on wide screens, for lists of items whose lines carry a
    /// secondary text and chips (<see cref="K7EntityRow"/>) rather than short section names.
    /// </summary>
    [Parameter] public bool WideIndex { get; set; }

    /// <summary>
    /// Side by side, the detail stays in view while the index scrolls. For an index that can be
    /// much longer than the screen.
    /// </summary>
    [Parameter] public bool StickyDetail { get; set; }

    [Parameter] public string Class { get; set; } = "";
}
