using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

public partial class K7ResultCount
{
    // A count of a usual length: the controls beside it barely move when the real one comes.
    private const int RoomCount = 88;

    [Parameter] public int Count { get; set; }

    /// <summary>The count is not known yet: it keeps its room and shows nothing, never a zero.</summary>
    [Parameter] public bool Loading { get; set; }
}
