using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// Search field of a list, with a button that unfolds its filters. Each filter is one child element
/// (a <c>div</c> around a <see cref="K7Select{TValue}"/>), laid out on two columns.
/// </summary>
public partial class K7ListFilterBar
{
    private bool _open;

    [Parameter] public string SearchText { get; set; } = "";
    [Parameter] public EventCallback<string> SearchTextChanged { get; set; }
    [Parameter] public string SearchPlaceholder { get; set; } = "";

    /// <summary>The filters. None hides the button.</summary>
    [Parameter] public RenderFragment? ChildContent { get; set; }

    /// <summary>Lights the button up and offers to reset the filters.</summary>
    [Parameter] public bool HasActiveFilter { get; set; }

    [Parameter] public EventCallback OnReset { get; set; }

    /// <summary>Start of the <c>data-testid</c> of the parts.</summary>
    [Parameter] public string TestId { get; set; } = "list";
}
