using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Discovery;

/// <summary>
/// The "followed seasons" line of a series: who follows the upcoming seasons, who follows it
/// while watching, which follow still waits for an administrator, and a way to stop it for
/// its author or an administrator.
/// </summary>
public partial class SerieFollowLine
{
    /// <summary>The follows of the series, at most one per option.</summary>
    [Parameter] public IReadOnlyList<SerieFollowDto> Follows { get; set; } = [];

    /// <summary>Disables the stop buttons while an action is on its way.</summary>
    [Parameter] public bool Busy { get; set; }

    /// <summary>Raised when the author or an administrator stops a follow.</summary>
    [Parameter] public EventCallback<SerieFollowDto> OnStop { get; set; }

    private string Describe(SerieFollowDto follow)
    {
        var kind = KindLabel(follow.Kind);
        return string.IsNullOrWhiteSpace(follow.UserName) ? kind : string.Format(L["By"], kind, follow.UserName);
    }

    private string KindLabel(SerieFollowKind kind) =>
        kind == SerieFollowKind.Watching ? L["KindWatching"] : L["KindUpcoming"];
}
