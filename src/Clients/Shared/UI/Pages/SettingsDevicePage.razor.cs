using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.Services.Diagnostics;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared;
using K7.Shared.Diagnostics;
using K7.Shared.Dtos.Devices;
using K7.Shared.Dtos.Diagnostics;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Pages;

public partial class SettingsDevicePage
{
    [Inject] private IDeviceService DeviceService { get; set; } = default!;
    [Inject] private IDeviceStorageService DeviceStorageService { get; set; } = default!;
    [Inject] private IPageFilterStorage PageFilters { get; set; } = default!;
    [Inject] private ILibraryService LibraryService { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private IJSRuntime JSRuntime { get; set; } = default!;
    [Inject] private NavigationManager NavigationManager { get; set; } = default!;
    [Inject] private IK7ServerService ApiClient { get; set; } = default!;
    [Inject] private IServerConnectionService ServerConnectionService { get; set; } = default!;
    [Inject] private IDiagnosticsService Diagnostics { get; set; } = default!;
    [Inject] private IClientDiagnosticReportBuilder ReportBuilder { get; set; } = default!;
    [Inject] private IDiagnosticReportSaver Saver { get; set; } = default!;
    [Inject] private IServerInfoService ServerInfoService { get; set; } = default!;
    [Inject] private IFeatureAccessService FeatureAccess { get; set; } = default!;

    private string? _backendUrl;
    private DeviceType? _deviceType;
    private bool? _hdrSupport;
    private DeviceCodecSummaryDto? _codecSummary;
    private bool _infoLoaded;
    private bool _clearingPreferences;
    private bool _includePlayback = true;
    private bool _downloadCopy;
    private bool _reportBusy;
    private bool _downloading;
    private bool _sendingReport;
    private bool _isAdmin;
    private bool _perfTraceEnabled = PerfTrace.IsEnabled;
    private string? _serverVersion;

    private const string BasePath = "/settings/device";

    [Parameter] public string? Section { get; set; }

    private static class DeviceSections
    {
        public const string Info = "info";
        public const string Codecs = "codecs";
        public const string Local = "local";
        public const string Troubleshooting = "troubleshooting";
        public const string Measurements = "measurements";
    }

    private IReadOnlyList<SettingsSection> Sections =>
    [
        new(DeviceSections.Info, Phosphor.Info, L["IdentitySection"], L["InfoDescription"]),
        new(DeviceSections.Local, Phosphor.Gear, L["LocalDataSection"], L["LocalDescription"]),
        new(DeviceSections.Troubleshooting, Phosphor.FileZip, L["TroubleshootingSection"], L["TroubleshootingDescription"]),
        ..(_isAdmin
            ? new SettingsSection[]
            {
                new(DeviceSections.Measurements, Phosphor.Timer, L["PerfTraceSection"], L["MeasurementsDescription"])
            }
            : [])
    ];

    private string? ResolvedSection => Section == DeviceSections.Codecs ? DeviceSections.Info : Section;

    private bool IsSectionOpen => Sections.Any(section => section.Key == ResolvedSection);

    private string ActiveSection => IsSectionOpen ? ResolvedSection! : DeviceSections.Info;

    private string ActiveSectionTitle => Sections.First(section => section.Key == ActiveSection).Title;

    private string DeviceTypeDisplay => _deviceType switch
    {
        DeviceType.Desktop => L["DeviceDesktop"],
        DeviceType.Phone => L["DevicePhone"],
        DeviceType.Tablet => L["DeviceTablet"],
        DeviceType.TV => L["DeviceTv"],
        DeviceType.Watch => L["DeviceWatch"],
        _ => L["Unavailable"]
    };

    private string HdrDisplay => _hdrSupport switch
    {
        true => S["Yes"],
        false => S["No"],
        _ => L["Unavailable"]
    };

    protected override void OnInitialized()
    {
        _backendUrl = ResolveBackendUrlDisplay();
    }

    protected override async Task OnInitializedAsync()
    {
        _deviceType = await DeviceService.GetDeviceTypeAsync();

        try
        {
            _hdrSupport = await DeviceService.GetHdrSupportAsync();
        }
        catch
        {
            _hdrSupport = null;
        }

        try
        {
            _codecSummary = await DeviceService.GetDeviceCodecSummaryAsync();
        }
        catch
        {
            _codecSummary = new DeviceCodecSummaryDto
            {
                Containers = [],
                AudioCodecs = [],
                VideoCodecs = []
            };
        }

        _infoLoaded = true;
        _isAdmin = await FeatureAccess.GetRoleAsync() == Roles.Administrator;

        try
        {
            _serverVersion = (await ServerInfoService.GetAboutInfoAsync())?.ServerVersion;
        }
        catch
        {
            // Version stays unknown when the server cannot be reached.
        }
    }

    private void OnIncludePlaybackChanged(bool value) => _includePlayback = value;

    private void OnDownloadCopyChanged(bool value) => _downloadCopy = value;

    private async Task OnPerfTraceChangedAsync(bool enabled)
    {
        _perfTraceEnabled = enabled;
        DeviceStorageService.Set(PreferenceKeys.PERF_TRACE_ENABLED, enabled);
        PerfTrace.SetEnabled(enabled);
        await PerfTrace.SyncJsAsync(JSRuntime);
    }

    private Task DownloadReportAsync() => SubmitReportAsync(store: false);

    private Task SendReportAsync() => SubmitReportAsync(store: true);

    private async Task SubmitReportAsync(bool store)
    {
        if (_reportBusy)
            return;

        _reportBusy = true;
        _downloading = !store;
        _sendingReport = store;
        try
        {
            var key = await ReportBuilder.GetRedactionKeyAsync();
            var payload = await ReportBuilder.BuildAsync(_includePlayback, key, _serverVersion);
            payload.Store = store;
            var bytes = await Diagnostics.SubmitDiagnosticReportAsync(payload);
            var saveLocally = !store || _downloadCopy;
            if (saveLocally && bytes.Length > 0)
                await Saver.SaveAsync(bytes, "k7-report.zip");

            var message = store
                ? (_downloadCopy ? L["SentAndDownloaded"] : L["Sent"])
                : L["Downloaded"];
            Snackbar.Add(message, K7Severity.Success);
        }
        catch
        {
            Snackbar.Add(store ? L["SendFailed"] : L["DownloadFailed"], K7Severity.Error);
        }
        finally
        {
            _reportBusy = false;
            _downloading = false;
            _sendingReport = false;
        }
    }

    private string? ResolveBackendUrlDisplay()
    {
        var storedUrl = DeviceStorageService.Get(PreferenceKeys.K7_SERVER_URL);
        if (!string.IsNullOrEmpty(storedUrl))
            return storedUrl;

        return ApiClient.HttpClient.BaseAddress?.AbsoluteUri;
    }

    private async Task ChangeBackendUrl()
    {
        var confirmed = await DialogService.ShowMessageBoxAsync(
            L["ChangeServerUrlTitle"],
            L["ChangeServerUrlWarning"],
            yesText: S["Confirm"],
            cancelText: S["Cancel"]);

        if (confirmed is not true)
            return;

        ServerConnectionService.DisconnectAndReset();
    }

    /// <summary>What only this device stores. Goes to the setting picked in the dialog.</summary>
    private async Task ShowLocalSettingsAsync()
    {
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Medium, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<DeviceSettingsDialog>(L["LocalSettings"], new K7DialogParameters<DeviceSettingsDialog>(), options);
        if (await dialog.Result is { Canceled: false, Data: string href })
            NavigationManager.NavigateTo(href);
    }

    private async Task ClearAllPreferencesAsync()
    {
        if (_clearingPreferences)
            return;

        var confirmed = await DialogService.ShowMessageBoxAsync(
            L["ClearAllPreferencesTitle"],
            L["ClearAllPreferencesMessage"],
            yesText: L["ClearAllPreferences"], danger: true,
            cancelText: S["Cancel"],
            maxWidth: K7DialogMaxWidth.Small);

        if (confirmed is not true)
            return;

        _clearingPreferences = true;
        try
        {
            DeviceStorageService.ClearAllPreferences();
            await ListFilterKeys.ClearAllAsync(PageFilters, LibraryService);
            await JSRuntime.InvokeVoidAsync("K7.clearSavedTheme");
            Snackbar.Add(L["ClearPreferencesSuccess"], K7Severity.Success);
            NavigationManager.NavigateTo(NavigationManager.Uri, forceLoad: true);
        }
        catch (Exception ex)
        {
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
        }
        finally
        {
            _clearingPreferences = false;
        }
    }
}
