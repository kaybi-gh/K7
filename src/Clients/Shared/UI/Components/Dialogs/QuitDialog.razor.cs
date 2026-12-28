using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Dialogs;

public enum QuitChoice
{
    Close,
    SignOut
}

/// <summary>
/// What "Quit" means in an app: close K7 and stay signed in, or sign out, which takes the
/// profile off the device. Picking a line is the answer, there is nothing to confirm.
/// </summary>
public partial class QuitDialog
{
    [CascadingParameter] private IK7DialogInstance Dialog { get; set; } = null!;

    [Inject] private IAppExitService AppExit { get; set; } = default!;

    private void Choose(QuitChoice choice) => Dialog.Close(K7DialogResult.Ok(choice));

    private void Cancel() => Dialog.Close(K7DialogResult.Cancel());
}
