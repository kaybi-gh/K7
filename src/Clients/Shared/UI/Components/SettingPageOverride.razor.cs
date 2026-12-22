using K7.Clients.Shared.UI.Helpers;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// Mark at the top of a page that belongs to the account or to the server as a whole: its rows
/// do not follow the server one by one. Shows nothing while the page follows the server.
/// </summary>
public partial class SettingPageOverride
{
    [CascadingParameter] private SettingOverrides? Overrides { get; set; }

    [Parameter, EditorRequired] public string SettingId { get; set; } = "";

    /// <summary>Name of the page, for screen readers.</summary>
    [Parameter, EditorRequired] public string Label { get; set; } = "";
}
