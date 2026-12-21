using K7.Clients.Shared.UI.Components;
using K7.Shared.Dtos;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Dialogs;

/// <summary>
/// The playback settings an account chose for itself, next to the defaults of the server, so an
/// administrator can tell its owner what to reset.
/// </summary>
public partial class AdminUserSettingsDialog
{
    private IReadOnlyList<SettingOverrideDto> _choices = [];
    private bool _loading = true;
    private bool _failed;

    [CascadingParameter] private IK7DialogInstance Dialog { get; set; } = null!;

    [Inject] private IUserAdminService UserAdmin { get; set; } = default!;

    [Parameter, EditorRequired] public Guid UserId { get; set; }

    protected override async Task OnInitializedAsync()
    {
        try
        {
            _choices = await UserAdmin.GetUserSettingOverridesAsync(UserId);
        }
        catch (Exception)
        {
            _failed = true;
        }

        _loading = false;
    }
}
