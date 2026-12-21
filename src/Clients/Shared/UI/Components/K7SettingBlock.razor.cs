using K7.Clients.Shared.UI.Helpers;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// Setting whose control already carries its label (a slider): gives it the address and the
/// "changed" mark of a <see cref="K7SettingRow"/>.
/// </summary>
public partial class K7SettingBlock
{
    [CascadingParameter] private SettingOverrides? Overrides { get; set; }

    /// <summary>One of <see cref="SettingIds"/>.</summary>
    [Parameter, EditorRequired] public string SettingId { get; set; } = "";

    /// <summary>Name of the setting, for screen readers.</summary>
    [Parameter, EditorRequired] public string Label { get; set; } = "";

    [Parameter] public RenderFragment? ChildContent { get; set; }
}
