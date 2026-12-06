using System.Globalization;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components.Retrospectives;
using K7.Shared.Dtos;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.MySpace;

public partial class MySpaceRetrospectivePage
{
    private bool _isLoading = true;
    private bool _enabled;
    private bool _publicLinksEnabled;
    private IReadOnlyList<int> _years = [];
    private int _year;
    private string _timeZoneId = "UTC";
    private RetrospectiveDto? _retrospective;

    private bool HasStory => !_isLoading && _enabled && _retrospective is { IsEmpty: false };

    [Inject] private IRetrospectiveService RetrospectiveService { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;

    protected override async Task OnInitializedAsync()
    {
        _timeZoneId = RetrospectiveLinks.GetLocalTimeZoneId();
        try
        {
            var availability = await RetrospectiveService.GetRetrospectiveAvailabilityAsync();
            _enabled = availability.Enabled;
            _publicLinksEnabled = availability.PublicLinksEnabled;
            _years = availability.Years;

            if (_enabled)
            {
                await ReportTimeZoneAsync(availability.TimeZoneId);
                if (_years.Count > 0)
                {
                    _year = _years[0];
                    await LoadRetrospectiveAsync();
                }
            }
        }
        catch (HttpRequestException)
        {
            _enabled = false;
        }
        finally
        {
            _isLoading = false;
        }
    }

    /// <summary>
    /// Shared views (profile, federation) are computed without this device: the server reads
    /// them in the time zone last reported here.
    /// </summary>
    private async Task ReportTimeZoneAsync(string? known)
    {
        if (string.Equals(known, _timeZoneId, StringComparison.Ordinal))
            return;

        try
        {
            await RetrospectiveService.SetMyTimeZoneAsync(_timeZoneId);
        }
        catch (HttpRequestException)
        {
            // The own view passes the time zone itself: nothing to tell the user.
        }
    }

    private async Task OnYearChangedAsync(int year)
    {
        if (year == _year)
            return;

        _year = year;
        _isLoading = true;
        try
        {
            await LoadRetrospectiveAsync();
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task LoadRetrospectiveAsync()
    {
        try
        {
            _retrospective = await RetrospectiveService.GetMyRetrospectiveAsync(_year, _timeZoneId);
        }
        catch (HttpRequestException)
        {
            _retrospective = null;
            Snackbar.Add(L["ErrorLoad"], K7Severity.Error);
        }
    }

    private async Task OpenShareDialogAsync()
    {
        var parameters = new K7DialogParameters<RetrospectiveShareDialog>
        {
            { x => x.Year, _year },
            { x => x.TimeZoneId, _timeZoneId },
            { x => x.PublicLinksEnabled, _publicLinksEnabled }
        };
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Medium, FullWidth = true };
        await DialogService.ShowAsync<RetrospectiveShareDialog>(
            string.Format(L["ShareDialogTitle"], FormatYear(_year)), parameters, options);
    }

    private static string FormatYear(int year) => year.ToString(CultureInfo.InvariantCulture);
}
