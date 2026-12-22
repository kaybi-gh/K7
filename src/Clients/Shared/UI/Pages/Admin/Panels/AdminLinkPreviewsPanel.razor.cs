using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Helpers;
using K7.Shared.Dtos;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Pages.Admin.Panels;

public partial class AdminLinkPreviewsPanel
{
    public const string BasePath = "/admin/shares/link-previews";

    private ServerFeatureFlagsDto _flags = new();
    private bool _saving;
    private SettingsSaveState _saveState;
    private bool _isLoading = true;

    [Inject] private IServerPreferencesService ServerPreferencesService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private IStringLocalizer<SharedResource> S { get; set; } = default!;

    // The example mirrors what the server writes for a movie (GetLinkPreviewQuery and
    // LinkPreviewDocument.ResolveTitle): the type when the title is withheld, the description
    // and the card of the server when the overview or the artwork are.
    private string ExampleTitle =>
        _flags.LinkPreviewShowsTitle ? L["ExampleTitle"] : L["ExampleType"];

    private string ExampleDescription =>
        _flags.LinkPreviewShowsDescription ? L["ExampleDescription"] : L["ExampleServerDescription"];

    protected override async Task OnInitializedAsync()
    {
        try
        {
            _flags = (await ServerPreferencesService.GetServerFeatureFlagsAsync())
                .WithLinkPreviewContentSettings();
        }
        finally
        {
            _isLoading = false;
        }
    }

    private Task OnLinkPreviewArtworkChangedAsync(bool shown) =>
        SaveLinkPreviewFlagsAsync(flags => flags with { LinkPreviewShowsArtwork = shown });

    private Task OnLinkPreviewTitleChangedAsync(bool shown) =>
        SaveLinkPreviewFlagsAsync(flags => flags with { LinkPreviewShowsTitle = shown });

    private Task OnLinkPreviewDescriptionChangedAsync(bool shown) =>
        SaveLinkPreviewFlagsAsync(flags => flags with { LinkPreviewShowsDescription = shown });

    private Task OnShareLinkPreviewsChangedAsync(bool enabled) =>
        SaveLinkPreviewFlagsAsync(flags => flags with { ShareLinkPreviewsEnabled = enabled });

    /// <summary>
    /// Switches: saved as soon as one is flipped, without the Save bar. The change is applied
    /// to the flags as the server has them now, so another setting saved meanwhile is kept.
    /// </summary>
    private async Task SaveLinkPreviewFlagsAsync(Func<ServerFeatureFlagsDto, ServerFeatureFlagsDto> change)
    {
        if (_saving || change(_flags) == _flags)
            return;

        var previous = _flags;
        _saving = true;
        // Shown right away: the example below follows the switch, not the round trip.
        _flags = change(previous);
        _saveState = SettingsSaveState.Saving;
        try
        {
            // A server that had link previews off is saved with the switches that say the
            // same thing, then the change.
            var current = await ServerPreferencesService.GetServerFeatureFlagsAsync();
            var saved = change(current.WithLinkPreviewContentSettings());
            await ServerPreferencesService.UpdateServerFeatureFlagsAsync(saved);
            _flags = saved;
            _saveState = SettingsSaveState.Saved;
        }
        catch (Exception ex)
        {
            _flags = previous;
            _saveState = SettingsSaveState.Failed;
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
        }
        finally
        {
            _saving = false;
        }
    }
}
