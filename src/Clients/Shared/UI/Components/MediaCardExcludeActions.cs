using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Server.Domain.Constants;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

internal static class MediaCardExcludeActions
{
    public static async Task<(bool CanExclude, bool IsAdmin)> LoadPermissionsAsync(IFeatureAccessService featureAccess)
    {
        var role = await featureAccess.GetRoleAsync();
        return (
            role is not null and not Roles.Guest,
            role == Roles.Administrator);
    }

    public static async Task<bool> ExcludeForSelfAsync(
        MediaCardViewModel model,
        IUserAdminService userAdminService,
        IK7Snackbar snackbar,
        IStringLocalizer<SharedResource> strings)
    {
        try
        {
            var excluded = await userAdminService.ToggleMediaExclusionAsync(Guid.Parse(model.Id));
            snackbar.Add(
                excluded ? string.Format(strings["Hidden"], model.Title) : string.Format(strings["Unhidden"], model.Title),
                K7Severity.Success);
            return excluded;
        }
        catch (Exception ex)
        {
            snackbar.Add(string.Format(strings["ErrorWithDetails"], ex.Message), K7Severity.Error);
            return false;
        }
    }

    /// <summary>
    /// The single "Hide" entry. An administrator chooses for whom in a dialog, themselves
    /// included; anyone else hides the media from their own pages at once.
    /// </summary>
    /// <param name="onHideForSelf">What the page does to hide the media from its own user, or show it again.</param>
    public static async Task HideAsync(
        MediaCardViewModel model,
        bool isAdmin,
        EventCallback onHideForSelf,
        IK7DialogService dialogService,
        IK7Snackbar snackbar,
        IStringLocalizer<SharedResource> strings)
    {
        if (!isAdmin)
        {
            await onHideForSelf.InvokeAsync();
            return;
        }

        var parameters = new K7DialogParameters<ExcludeMediaForUsersDialog>
        {
            { x => x.MediaId, Guid.Parse(model.Id) },
            { x => x.MediaTitle, model.Title }
        };
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await dialogService.ShowAsync<ExcludeMediaForUsersDialog>(strings["Hide"], parameters, options);
        var result = await dialog.Result;
        if (result is not { Canceled: false, Data: ExcludeMediaForUsersDialog.Changes changes })
            return;

        if (changes.Others)
            snackbar.Add(strings["ExclusionsUpdated"], K7Severity.Success);
        if (changes.Self)
            await onHideForSelf.InvokeAsync();
    }

    public static async Task ExcludeForOthersAsync(
        MediaCardViewModel model,
        IK7DialogService dialogService,
        IK7Snackbar snackbar,
        IStringLocalizer<SharedResource> strings)
    {
        var parameters = new K7DialogParameters<ExcludeMediaForUsersDialog>
        {
            { x => x.MediaId, Guid.Parse(model.Id) },
            { x => x.MediaTitle, model.Title }
        };
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await dialogService.ShowAsync<ExcludeMediaForUsersDialog>(strings["HideForUser"], parameters, options);
        var result = await dialog.Result;

        if (result is { Canceled: false })
            snackbar.Add(strings["ExclusionsUpdated"], K7Severity.Success);
    }
}
