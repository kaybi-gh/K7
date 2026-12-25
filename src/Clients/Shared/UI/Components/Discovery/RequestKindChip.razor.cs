using K7.Shared.Dtos.Discovery;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Discovery;

/// <summary>The kind of a line of the request lists, as a chip, so the three kinds read apart in one list.</summary>
public partial class RequestKindChip
{
    [Parameter, EditorRequired] public RequestEntryKind Kind { get; set; }

    private string ChipIcon => Kind switch
    {
        RequestEntryKind.Problem => "warning",
        RequestEntryKind.Wish => "bookmark-simple",
        _ => "paper-plane-tilt"
    };

    /// <summary>The value of a filter on the kind, and the reverse.</summary>
    public static string ToFilterValue(RequestEntryKind kind) => kind switch
    {
        RequestEntryKind.Problem => "problem",
        RequestEntryKind.Wish => "wish",
        _ => "request"
    };
}
