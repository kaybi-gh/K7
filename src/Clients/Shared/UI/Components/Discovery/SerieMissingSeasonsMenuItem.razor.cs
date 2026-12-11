using K7.Shared.Dtos.Discovery;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Discovery;

/// <summary>
/// "Request the missing seasons" in the overflow menu of a series of the catalog: it shows when
/// the account can use at least one way of asking for the series (<see cref="SerieRequestPlan"/>):
/// seasons the server lacks within its quota, or a follow the series does not have. When only a
/// follow is left it reads "Follow this series". The page opens the request on click.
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

    /// <summary>The account can use one of the ways of asking for the series: the server says so, and so does the plan.</summary>
    public static bool CanAsk(SerieRequestOptionsDto? options) =>
        options is { CanRequest: true } && PlanOf(options).CanRequest;

    /// <summary>Only a follow is left: no season can be asked now.</summary>
    public static bool FollowsOnly(SerieRequestOptionsDto? options) =>
        options is not null && PlanOf(options).FollowsOnly;

    private static SerieRequestPlan PlanOf(SerieRequestOptionsDto options) =>
        SerieRequestPlan.Of(options.Seasons, options.Follows, options.RequestRights, options.QuotaRemaining);
}
