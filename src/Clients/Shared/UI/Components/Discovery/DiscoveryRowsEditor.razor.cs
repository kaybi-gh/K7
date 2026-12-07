using K7.Shared.Dtos.Discovery;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Discovery;

/// <summary>
/// Edits which kinds of rows the Discover page shows and in which order. The same editor serves
/// the personal settings and the default of the server; the page that hosts it saves.
/// </summary>
public partial class DiscoveryRowsEditor
{
    /// <summary>The kinds, in order. The editor reorders and changes this list in place.</summary>
    [Parameter, EditorRequired] public List<DiscoveryRowPreferenceDto> Rows { get; set; } = [];

    [Parameter] public bool Disabled { get; set; }

    [Parameter] public EventCallback OnChanged { get; set; }

    private Task SetEnabledAsync(DiscoveryRowPreferenceDto row, bool enabled)
    {
        row.Enabled = enabled;
        return NotifyAsync();
    }

    private Task NotifyAsync() => OnChanged.InvokeAsync();
}
