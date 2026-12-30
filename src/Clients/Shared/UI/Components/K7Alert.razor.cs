using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// A message that stays in the page, beside what it is about. What just happened goes to
/// <c>IK7Snackbar</c>, and the error of a field goes under the field.
/// </summary>
public partial class K7Alert
{
    [Parameter] public RenderFragment? ChildContent { get; set; }
    [Parameter] public K7Severity Severity { get; set; } = K7Severity.Info;
    [Parameter] public string Class { get; set; } = "";

    private string Role => Severity is K7Severity.Error or K7Severity.Warning ? "alert" : "status";
}
