using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Dialogs;

/// <summary>
/// Asks why a media request is refused. The reason is optional and is shown to the user who
/// asked. Closes with the reason as a string, empty when none was given.
/// </summary>
public partial class DeclineMediaRequestDialog
{
    /// <summary>Longest reason the server accepts.</summary>
    private const int MaxReasonLength = 1000;

    private string? _reason = "";

    [CascadingParameter] private IK7DialogInstance Dialog { get; set; } = null!;

    /// <summary>Title of the requested movie or series.</summary>
    [Parameter] public string Title { get; set; } = "";

    private void Cancel() => Dialog.Cancel();

    private void Submit() => Dialog.Close(K7DialogResult.Ok((_reason ?? "").Trim()));
}
