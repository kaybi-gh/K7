using K7.Clients.Shared.UI.Helpers;
using K7.Shared.Dtos;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// Says that the account chose this setting, and gives it back to the server on a click. The
/// button names the value the setting would take.
/// </summary>
public partial class SettingOverrideMark
{
    private bool _following;

    [Inject] private IStringLocalizerFactory Localizers { get; set; } = default!;

    [Parameter, EditorRequired] public SettingOverrides Overrides { get; set; } = default!;

    [Parameter, EditorRequired] public SettingOverrideDto Choice { get; set; } = default!;

    /// <summary>Name of the setting, for screen readers.</summary>
    [Parameter] public string Label { get; set; } = "";

    private string FollowLabel => string.Format(
        L[Choice.LibraryId is null ? "FollowServer" : "FollowGlobal"],
        new InheritedSettingTexts(Localizers).Inherited(Choice));

    private async Task FollowAsync()
    {
        if (_following)
            return;

        _following = true;
        try
        {
            await Overrides.FollowServerAsync(Choice);
        }
        finally
        {
            _following = false;
        }
    }
}
