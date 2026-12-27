using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>A titled card of settings in a <see cref="SkinSettingsFrame"/>.</summary>
public partial class SkinSettingsSection
{
    [Parameter, EditorRequired] public string Title { get; set; } = "";

    [Parameter] public string? Id { get; set; }

    /// <summary>Buttons at the end of the title.</summary>
    [Parameter] public RenderFragment? Actions { get; set; }

    /// <summary>What an action opens, between the title and the card.</summary>
    [Parameter] public RenderFragment? Above { get; set; }

    [Parameter] public RenderFragment? ChildContent { get; set; }
}
