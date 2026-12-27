using K7.Server.Domain.Enums;
using K7.Shared.Enums;
using K7.Shared.Theming;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// The frame shared by the settings of the media pages and of the players: the type of device,
/// a preview that stays in view, whose settings are on screen, then the settings.
/// </summary>
public partial class SkinSettingsFrame
{
    [Parameter, EditorRequired] public AppearanceSettingsDto Settings { get; set; } = new();

    [Parameter, EditorRequired] public SkinPreviewKind Kind { get; set; }

    [Parameter] public MediaPageKind? PageKind { get; set; }

    [Parameter] public MediaPageRows? PickedRow { get; set; }

    [Parameter] public string SampleTitle { get; set; } = "";

    /// <summary>The type of device being set up. Unknown stands for all of them.</summary>
    [Parameter] public DeviceType Scope { get; set; }

    [Parameter] public EventCallback<DeviceType> ScopeChanged { get; set; }

    /// <summary>Whose settings are on screen: the defaults, the shared ones, the ones of this device.</summary>
    [Parameter] public string? Note { get; set; }

    /// <summary>The look on screen is not the one this device keeps.</summary>
    [Parameter] public bool PreviewOnly { get; set; }

    /// <summary>There is something to reset here.</summary>
    [Parameter] public bool Customized { get; set; }

    [Parameter] public EventCallback OnReset { get; set; }

    /// <summary>What comes before the devices.</summary>
    [Parameter] public RenderFragment? Top { get; set; }

    [Parameter] public RenderFragment? ChildContent { get; set; }

    // A video plays on the side of a phone: every device shows the same picture.
    private IReadOnlyList<DeviceType> PreviewDevices => (Scope, Kind) switch
    {
        (DeviceType.Unknown, SkinPreviewKind.VideoPlayer) => [DeviceType.Desktop],
        (DeviceType.Unknown, _) => [DeviceType.Desktop, DeviceType.Phone],
        _ => [Scope]
    };

    private string DeviceName(DeviceType device) => L[device is DeviceType.Unknown ? "Scope_AllDevices" : $"Scope_{device}"];
}
