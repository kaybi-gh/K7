using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Dialogs;

public partial class ConfirmDeleteUserDialog
{
    [CascadingParameter] private IK7DialogInstance Dialog { get; set; } = null!;
    [Parameter] public string DisplayName { get; set; } = "";

    // What comes before and after the name, which is in bold.
    private string[] _message = ["", ""];

    protected override void OnInitialized() => _message = L["Message"].Value.Split("{0}", 2);

    private void Cancel() => Dialog.Cancel();
    private void Confirm() => Dialog.Close(K7DialogResult.Ok(true));
}
