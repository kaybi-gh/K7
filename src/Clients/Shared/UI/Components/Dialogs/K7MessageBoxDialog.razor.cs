using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Dialogs;

public partial class K7MessageBoxDialog
{
    [CascadingParameter] private IK7DialogInstance Dialog { get; set; } = default!;

    [Parameter] public string Message { get; set; } = "";
    [Parameter] public string? Icon { get; set; }
    [Parameter] public string YesText { get; set; } = "OK";
    [Parameter] public string? NoText { get; set; }
    [Parameter] public string? CancelText { get; set; }
    [Parameter] public object? CancelResult { get; set; }

    /// <summary>What is confirmed deletes something: the button is red and the dialog starts on Cancel.</summary>
    [Parameter] public bool Danger { get; set; }

    private bool StartsOnCancel => Danger && !string.IsNullOrEmpty(CancelText);
}
