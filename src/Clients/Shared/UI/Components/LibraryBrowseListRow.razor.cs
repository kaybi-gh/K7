using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

public partial class LibraryBrowseListRow
{
    [Parameter] public RenderFragment? ChildContent { get; set; }

    /// <summary>What stands between the link and the buttons, and is not part of the link: stars, a duration.</summary>
    [Parameter] public RenderFragment? EndContent { get; set; }

    [Parameter] public RenderFragment? Actions { get; set; }
}
