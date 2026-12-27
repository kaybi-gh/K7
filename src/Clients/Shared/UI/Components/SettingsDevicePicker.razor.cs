using K7.Server.Domain.Enums;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// The type of device some settings are for, by its icon, with the name of the picked one next to
/// them: theme and language, media pages, players. Unknown stands for every device.
/// </summary>
public partial class SettingsDevicePicker
{
    [Parameter] public DeviceType Value { get; set; }

    [Parameter] public EventCallback<DeviceType> ValueChanged { get; set; }

    private IReadOnlyList<ButtonGroupOption<DeviceType>> Options =>
    [
        new(DeviceType.Unknown, Icon: Phosphor.Devices, Title: Name(DeviceType.Unknown)),
        new(DeviceType.Desktop, Icon: Phosphor.Desktop, Title: Name(DeviceType.Desktop)),
        new(DeviceType.Phone, Icon: Phosphor.DeviceMobile, Title: Name(DeviceType.Phone)),
        new(DeviceType.Tablet, Icon: Phosphor.DeviceTablet, Title: Name(DeviceType.Tablet)),
        new(DeviceType.TV, Icon: Phosphor.Television, Title: Name(DeviceType.TV))
    ];

    private string Name(DeviceType device) => L[device is DeviceType.Unknown ? "Scope_AllDevices" : $"Scope_{device}"];
}
