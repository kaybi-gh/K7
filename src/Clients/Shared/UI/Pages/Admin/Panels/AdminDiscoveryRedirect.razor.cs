using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Panels;

/// <summary>
/// The former addresses of the Discover settings (<c>/admin/discovery</c> and its groups). Saved
/// shortcuts and links still point at them: each leads to where its settings are now.
/// </summary>
public partial class AdminDiscoveryRedirect
{
    [Inject] private NavigationManager Navigation { get; set; } = default!;

    /// <summary>The group of an older address of the page, which had groups.</summary>
    [Parameter] public string? Section { get; set; }

    /// <summary>
    /// Where an older address leads: the groups of the requests to the same group of the request
    /// settings, anything else to the Discover settings.
    /// </summary>
    public static string MovedTo(string? section) => section?.ToLowerInvariant() switch
    {
        AdminRequestSettingsPanel.QuotasSection
            or AdminRequestSettingsPanel.MoviesSection
            or AdminRequestSettingsPanel.SeriesSection
            or AdminRequestSettingsPanel.MusicSection => AdminRequestSettingsPanel.SectionHref(section.ToLowerInvariant()),
        _ => AdminDiscoverRowsPanel.BasePath
    };

    protected override void OnParametersSet() => Navigation.NavigateTo(MovedTo(Section), replace: true);
}
