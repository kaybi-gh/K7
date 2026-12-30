using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Server.Domain.Enums;

namespace K7.Clients.Shared.UI.Extensions;

public static class K7DialogServiceExtensions
{
    public static K7DialogOptions CreatePinDialogOptions(DeviceType deviceType) => new()
    {
        MaxWidth = K7DialogMaxWidth.ExtraSmall,
        FullWidth = false,
        FullScreen = deviceType is DeviceType.Phone or DeviceType.Tablet,
        CloseOnEscapeKey = true,
        // Header close sits top-right and spatial-nav skips the centered keypad to Cancel.
        // Escape / Cancel / platform back still dismiss.
        CloseButton = false
    };

    public static async Task<bool?> ShowMessageBoxAsync(
        this IK7DialogService service,
        string title,
        string message,
        string yesText = "OK",
        string? noText = null,
        string? cancelText = null,
        string? icon = null,
        K7DialogMaxWidth maxWidth = K7DialogMaxWidth.ExtraSmall,
        bool danger = false)
    {
        var parameters = new K7DialogParameters();
        parameters["Message"] = message;
        parameters["YesText"] = yesText;
        parameters["NoText"] = noText;
        parameters["CancelText"] = cancelText;
        parameters["Icon"] = icon;
        parameters["Danger"] = danger;

        var options = new K7DialogOptions { MaxWidth = maxWidth, FullWidth = true };
        var dialog = await service.ShowAsync<K7MessageBoxDialog>(title, parameters, options);
        var result = await dialog.Result;

        if (result is null || result.Canceled)
            return null;

        return result.Data as bool?;
    }
}
