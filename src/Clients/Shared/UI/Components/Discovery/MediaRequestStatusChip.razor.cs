using K7.Server.Domain.Enums;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Discovery;

/// <summary>Where a request for a title stands, as a chip.</summary>
public partial class MediaRequestStatusChip
{
    [Parameter, EditorRequired] public MediaRequestStatus Status { get; set; }

    private string ChipColor => Status switch
    {
        MediaRequestStatus.Pending => "warning",
        MediaRequestStatus.Approved => "primary",
        MediaRequestStatus.Available => "success",
        _ => "error"
    };

    private string ChipIcon => Status switch
    {
        MediaRequestStatus.Pending => "hourglass",
        MediaRequestStatus.Approved => "download-simple",
        MediaRequestStatus.Available => "check-circle",
        MediaRequestStatus.Declined => "prohibit",
        _ => "warning"
    };
}
