using K7.Clients.Shared.Models;
using K7.Shared.Dtos;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Panels;

public partial class AdminRetrospectivesPanel
{
    private bool _isLoading = true;
    private bool _isSaving;
    private ServerFeatureFlagsDto _flags = new();
    private IReadOnlyList<RetrospectiveLinkDto> _links = [];

    [Inject] private IServerPreferencesService ServerPreferences { get; set; } = default!;
    [Inject] private IRetrospectiveService RetrospectiveService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;

    protected override async Task OnInitializedAsync()
    {
        try
        {
            _flags = await ServerPreferences.GetServerFeatureFlagsAsync() ?? new ServerFeatureFlagsDto();
            await LoadLinksAsync();
        }
        catch (HttpRequestException)
        {
            Snackbar.Add(L["ErrorAction"], K7Severity.Error);
        }
        finally
        {
            _isLoading = false;
        }
    }

    private Task OnEnabledChangedAsync(bool enabled) =>
        SaveAsync(flags => flags with { RetrospectivesEnabled = enabled });

    private Task OnPublicLinksChangedAsync(bool enabled) =>
        SaveAsync(flags => flags with { RetrospectivePublicLinksEnabled = enabled });

    /// <summary>
    /// The change is applied to the flags as the server has them now, so another setting
    /// saved meanwhile is kept. Turning a switch off closes the links at once; none is deleted.
    /// </summary>
    private async Task SaveAsync(Func<ServerFeatureFlagsDto, ServerFeatureFlagsDto> change)
    {
        if (_isSaving || change(_flags) == _flags)
            return;

        _isSaving = true;
        try
        {
            var current = await ServerPreferences.GetServerFeatureFlagsAsync() ?? new ServerFeatureFlagsDto();
            var saved = change(current);
            await ServerPreferences.UpdateServerFeatureFlagsAsync(saved);
            _flags = saved;
            await LoadLinksAsync();
        }
        catch (HttpRequestException)
        {
            Snackbar.Add(L["ErrorAction"], K7Severity.Error);
        }
        finally
        {
            _isSaving = false;
        }
    }

    private async Task LoadLinksAsync()
    {
        if (!_flags.RetrospectivesEnabled)
        {
            _links = [];
            return;
        }

        try
        {
            _links = await RetrospectiveService.GetRetrospectiveLinksAsync(all: true);
        }
        catch (HttpRequestException)
        {
            _links = [];
        }
    }
}
