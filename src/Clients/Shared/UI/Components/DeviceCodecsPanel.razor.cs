using K7.Shared.Dtos.Devices;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>What a device can decode: containers, video, audio and subtitles.</summary>
public partial class DeviceCodecsPanel
{
    [Parameter, EditorRequired] public DeviceCodecSummaryDto Summary { get; set; } = default!;
}
