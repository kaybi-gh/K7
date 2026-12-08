using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Dialogs;

/// <summary>
/// Resolves or dismisses a reported problem, with an optional note the reporter reads. Closes
/// with the note as a string, empty when none was given.
/// </summary>
public partial class CloseMediaIssueDialog
{
    private string? _note = "";

    [CascadingParameter] private IK7DialogInstance Dialog { get; set; } = null!;

    /// <summary>Title of the media the problem is about.</summary>
    [Parameter] public string Title { get; set; } = "";

    /// <summary>True to resolve the problem, false to dismiss it.</summary>
    [Parameter] public bool Resolve { get; set; }

    private void Cancel() => Dialog.Cancel();

    private void Submit() => Dialog.Close(K7DialogResult.Ok((_note ?? "").Trim()));
}
