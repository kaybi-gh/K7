using K7.Shared.Dtos.Discovery;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Discovery;

/// <summary>
/// What the account chooses to see of Discover, within what it may see: a switch for the page
/// and the kinds of media it suggests. Shown only while the account may see Discover. It gives
/// the new choice with <see cref="VisibilityChanged"/>; the page saves it.
/// </summary>
public partial class DiscoveryVisibilityEditor
{
    /// <summary>What the account chose: the page hidden, the kinds it hides.</summary>
    [Parameter, EditorRequired] public DiscoveryVisibilityDto Visibility { get; set; } = new();

    /// <summary>The kinds the account may pick (<see cref="MediaRequestRights.Discover"/>).</summary>
    [Parameter, EditorRequired] public IReadOnlyList<string> Allowed { get; set; } = [];

    /// <summary>
    /// The kinds shown while it chose none. A kind it may pick outside of them is one the server
    /// does not suggest, and says so.
    /// </summary>
    [Parameter, EditorRequired] public IReadOnlyList<string> Defaults { get; set; } = [];

    [Parameter] public bool Disabled { get; set; }

    [Parameter] public EventCallback<DiscoveryVisibilityDto> VisibilityChanged { get; set; }

    private IReadOnlyList<string> Shown => Visibility.Shown(Allowed, Defaults);

    private Task SetPageAsync(bool shown) =>
        VisibilityChanged.InvokeAsync(Visibility with { Hidden = !shown });

    private Task SetKindsAsync(IReadOnlyList<string> picked) =>
        VisibilityChanged.InvokeAsync(Visibility.WithShown(Allowed, Defaults, picked));

    private string KindLabel(string kind)
    {
        var name = kind switch
        {
            MediaRequestRights.SerieDiscover => L["KindSeries"],
            MediaRequestRights.MusicDiscover => L["KindMusic"],
            _ => L["KindMovies"]
        };
        return Defaults.Contains(kind) ? name : string.Format(L["KindOffOnServer"], name.Value);
    }
}
