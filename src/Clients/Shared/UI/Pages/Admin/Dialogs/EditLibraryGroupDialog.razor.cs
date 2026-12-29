using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Requests;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Dialogs;

/// <summary>Renames a library group. The look of its card is set with the cards of Explore (<see cref="ExploreCardDialog"/>).</summary>
public partial class EditLibraryGroupDialog
{
    private string? _title;
    private bool _isSubmitting;

    [Inject] private ILibraryService LibraryService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;

    [CascadingParameter] private IK7DialogInstance Dialog { get; set; } = null!;

    [Parameter] public required LibraryGroupDto Group { get; set; }

    protected override void OnInitialized() => _title = Group.Title;

    private void Cancel() => Dialog.Cancel();

    private async Task Submit()
    {
        _isSubmitting = true;
        try
        {
            await LibraryService.UpdateLibraryGroupAsync(Group.Id, new UpdateLibraryGroupRequest { Title = _title?.Trim() });
            Dialog.Close(K7DialogResult.Ok(true));
        }
        catch (Exception ex)
        {
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
        }
        finally
        {
            _isSubmitting = false;
        }
    }
}
