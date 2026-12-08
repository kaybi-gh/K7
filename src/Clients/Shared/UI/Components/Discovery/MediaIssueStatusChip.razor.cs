using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Discovery;

/// <summary>Where a reported problem stands, as a chip.</summary>
public partial class MediaIssueStatusChip
{
    [Parameter, EditorRequired] public MediaIssueStatus Status { get; set; }

    private string Label => new MediaIssueLabels(L).Status(Status);

    private string ChipColor => Status switch
    {
        MediaIssueStatus.Open => "warning",
        MediaIssueStatus.Resolved => "success",
        _ => "default"
    };

    private string ChipIcon => Status switch
    {
        MediaIssueStatus.Open => "warning-circle",
        MediaIssueStatus.Resolved => "check-circle",
        _ => "prohibit"
    };
}
