using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

public partial class K7MenuItem
{
    [Parameter] public RenderFragment? ChildContent { get; set; }
    [Parameter] public string Icon { get; set; } = "";
    [Parameter] public bool Disabled { get; set; }

    /// <summary>Main action of the menu (play, open): shown first and emphasized.</summary>
    [Parameter] public bool Primary { get; set; }

    /// <summary>Destructive or hiding action: shown in the error color, in the last section.</summary>
    [Parameter] public bool Danger { get; set; }

    /// <summary>Short secondary text on the right, e.g. a position or a count.</summary>
    [Parameter] public string? Hint { get; set; }

    /// <summary>
    /// State of an entry that is an option, not an action: a box on the right, ticked or not. Null
    /// for an action. Set <see cref="PreventClose"/> to let several be changed in a row.
    /// </summary>
    [Parameter] public bool? Checked { get; set; }

    /// <summary>With <see cref="Checked"/>: one choice among the entries of its section, a tick on the current one.</summary>
    [Parameter] public bool Radio { get; set; }

    /// <summary>With <see cref="Checked"/>: a tick when on and nothing when off, in place of the box.</summary>
    [Parameter] public bool Tick { get; set; }

    [Parameter] public EventCallback OnClick { get; set; }
    [Parameter] public string Class { get; set; } = "";
    [Parameter] public bool PreventClose { get; set; }

    [CascadingParameter] private K7Menu? ParentMenu { get; set; }

    private string Role => Checked is null ? "menuitem" : Radio ? "menuitemradio" : "menuitemcheckbox";

    private async Task OnItemClick()
    {
        if (!PreventClose)
            ParentMenu?.Close();
        await OnClick.InvokeAsync();
    }
}
