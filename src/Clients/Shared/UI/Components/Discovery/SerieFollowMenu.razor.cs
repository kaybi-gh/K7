using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Discovery;

/// <summary>
/// The follow state of a series, in one place on the page of a series of the catalog and on the
/// page of a series outside it: a "Followed" action (an icon among the secondary actions when
/// <see cref="Compact"/>) whose menu lists each follow (who started it, for an administrator;
/// which one still waits for approval) and "Stop following" for its author or an administrator.
/// Temporary states (a request on its way) stay on the hero; this is the lasting one.
/// </summary>
public partial class SerieFollowMenu
{
    /// <summary>The follows of the series, at most one per kind.</summary>
    [Parameter] public IReadOnlyList<SerieFollowDto> Follows { get; set; } = [];

    /// <summary>Disables the menu while an action is on its way.</summary>
    [Parameter] public bool Busy { get; set; }

    /// <summary>An icon button, for a row of icon actions, instead of a labelled button.</summary>
    [Parameter] public bool Compact { get; set; }

    /// <summary>Raised when the author or an administrator stops a follow.</summary>
    [Parameter] public EventCallback<SerieFollowDto> OnStop { get; set; }

    // Every follow waits for an administrator: the series is not followed yet.
    private bool AllWaiting => Follows.All(f => !f.IsActive);

    private string StateLabel => AllWaiting ? L["FollowWaiting"] : L["Followed"];

    private string StateIcon => AllWaiting ? Phosphor.Hourglass : Phosphor.BellRinging;

    private string Describe(SerieFollowDto follow)
    {
        var kind = KindLabel(follow.Kind);
        return string.IsNullOrWhiteSpace(follow.UserName) ? kind : string.Format(L["By"], kind, follow.UserName);
    }

    private string KindLabel(SerieFollowKind kind) =>
        kind == SerieFollowKind.Watching ? L["KindWatching"] : L["KindUpcoming"];

    private static string KindIcon(SerieFollowKind kind) => kind == SerieFollowKind.Watching ? "eye" : "calendar-plus";

    private static string KindKey(SerieFollowKind kind) => kind.ToString().ToLowerInvariant();
}
