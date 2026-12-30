using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Discovery;

/// <summary>
/// Edits which kinds of rows the Discover page shows and in which order, one tab at a time:
/// movies, series and music each have their own rows. The same editor serves the personal
/// settings and the default of the server; the page that hosts it saves.
/// </summary>
public partial class DiscoveryRowsEditor
{
    /// <summary>The choices. The editor reorders and changes their lists of rows in place.</summary>
    [Parameter, EditorRequired] public DiscoveryPreferencesDto Preferences { get; set; } = new();

    /// <summary>
    /// The tabs offered (see <see cref="DiscoverKinds.Available"/>): the kinds that are on.
    /// With one, no selector shows; with none, nothing does.
    /// </summary>
    [Parameter, EditorRequired] public IReadOnlyList<MediaType> Kinds { get; set; } = [];

    [Parameter] public bool Disabled { get; set; }

    [Parameter] public EventCallback OnChanged { get; set; }

    /// <summary>The tab shown: the one picked (kept in the backing field) while it is still offered, else the first.</summary>
    private MediaType? Kind { get => DiscoverKinds.Resolve(Kinds, field); set; }

    private List<DiscoveryRowPreferenceDto> Rows =>
        Kind is { } kind ? DiscoveryPreferencesRules.RowsOf(Preferences, kind) : [];

    private void OnKindChanged(MediaType kind) => Kind = kind;

    private Task SetEnabledAsync(DiscoveryRowPreferenceDto row, bool enabled)
    {
        row.Enabled = enabled;
        return NotifyAsync();
    }

    private Task SetShowSeeAllAsync(bool show)
    {
        Preferences.ShowSeeAll = show;
        return NotifyAsync();
    }

    private Task NotifyAsync() => OnChanged.InvokeAsync();
}
