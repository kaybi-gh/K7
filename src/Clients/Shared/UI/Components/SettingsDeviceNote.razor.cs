using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>What stands under <see cref="SettingsDevicePicker"/>.</summary>
public partial class SettingsDeviceNote
{
    /// <summary>Whose settings are on screen: the defaults, the shared ones, the ones of this device.</summary>
    [Parameter] public string? Note { get; set; }

    /// <summary>The look on screen is not the one this device keeps.</summary>
    [Parameter] public bool PreviewOnly { get; set; }

    /// <summary>There is something to reset here.</summary>
    [Parameter] public bool Customized { get; set; }

    [Parameter] public EventCallback OnReset { get; set; }
}
