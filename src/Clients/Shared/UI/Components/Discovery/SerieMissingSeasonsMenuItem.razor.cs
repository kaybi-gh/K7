using K7.Shared.Dtos.Discovery;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Discovery;

/// <summary>
/// "Request the missing seasons" in the overflow menu of a series of the catalog: it shows when
/// the account may ask for seasons, the provider knows some the server lacks and the quota is
/// not used up. The page opens the request dialog on click.
/// </summary>
public partial class SerieMissingSeasonsMenuItem
{
    /// <summary>
    /// What the account may ask about the series; null when it may not ask (requests of series
    /// off, or no right to ask for series). Discover off does not hide it: completing a series
    /// of the catalog is an action of the catalog.
    /// </summary>
    [Parameter] public SerieRequestOptionsDto? Options { get; set; }

    /// <summary>Disables the entry while a request is on its way.</summary>
    [Parameter] public bool Busy { get; set; }

    [Parameter] public EventCallback OnClick { get; set; }

    /// <summary>The account may ask for seasons and the provider knows some the server lacks.</summary>
    public static bool CanAsk(SerieRequestOptionsDto? options) =>
        options is not null
        && options.Seasons.Any(s => s.CanRequest)
        && (options.RequestRights.Contains(MediaRequestRights.SerieSeason) || options.RequestRights.Contains(MediaRequestRights.SerieWhole))
        && options.QuotaRemaining is not 0;
}
