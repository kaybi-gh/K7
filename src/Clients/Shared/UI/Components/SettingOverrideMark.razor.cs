using K7.Clients.Shared.UI.Helpers;
using K7.Shared.Dtos;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// Says that the account chose this setting with the value the server has for it, and gives it
/// back to the server on a click.
/// </summary>
public partial class SettingOverrideMark
{
    private bool _following;

    [Inject] private IStringLocalizerFactory Localizers { get; set; } = default!;

    [Parameter, EditorRequired] public SettingOverrides Overrides { get; set; } = default!;

    [Parameter, EditorRequired] public SettingOverrideDto Choice { get; set; } = default!;

    /// <summary>Name of the setting, for screen readers.</summary>
    [Parameter] public string Label { get; set; } = "";

    private string FollowLabel => L[Choice.LibraryId is null ? "FollowServer" : "FollowGlobal"];

    private string Text
    {
        get
        {
            if (Choice.IsWhole)
                return L["Whole"];

            var origin = Choice.LibraryId is null ? "Server" : "Global";
            return Choice.SameAsInherited
                ? L[$"SameAs{origin}"]
                : string.Format(L[$"{origin}Value"], new InheritedSettingTexts(Localizers).Inherited(Choice));
        }
    }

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
