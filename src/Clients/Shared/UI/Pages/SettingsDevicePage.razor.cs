using System.Reflection;
using System.Text.Json;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.Services.Diagnostics;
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
    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private IJSRuntime JSRuntime { get; set; } = default!;
    [Inject] private NavigationManager NavigationManager { get; set; } = default!;
    [Inject] private IK7ServerService ApiClient { get; set; } = default!;
    [Inject] private IServerConnectionService ServerConnectionService { get; set; } = default!;
    [Inject] private IDiagnosticsService Diagnostics { get; set; } = default!;
    [Inject] private IClientDiagnosticLog Log { get; set; } = default!;
    [Inject] private IDiagnosticExtraLogs ExtraLogs { get; set; } = default!;
    [Inject] private IDiagnosticReportSaver Saver { get; set; } = default!;
    [Inject] private IPlayerService PlayerService { get; set; } = default!;
    [Inject] private IAudioPlayerService AudioPlayer { get; set; } = default!;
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
    private string _clientVersion = "unknown";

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
        _clientVersion = Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? "unknown";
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
            var key = Log.RedactionKey;
            if (string.IsNullOrEmpty(key))
            {
                try
                {
                    key = await Diagnostics.GetDiagnosticRedactionKeyAsync();
                    Log.SetRedactionKey(key);
                }
                catch
                {
                    key = null;
                }
            }

            var payload = await BuildReportPayloadAsync(key);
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

    private async Task<ClientDiagnosticReportPayload> BuildReportPayloadAsync(string? key)
    {
        var codecs = await DeviceService.GetDeviceCodecSummaryAsync();
        var os = await DeviceService.GetOperatingSystemAsync();
        var screen = "0x0";
        try
        {
            screen = await JSRuntime.InvokeAsync<string>("K7.diagnosticScreen") ?? screen;
        }
        catch
        {
            // Screen size is optional.
        }

        Guid? deviceId = Guid.TryParse(DeviceService.GetDeviceId(), out var parsed) ? parsed : null;
        var config = JsonSerializer.Serialize(new
        {
            serverVersion = DisplayVersion(_serverVersion),
            clientType = DeviceService.GetClientType().ToString(),
            operatingSystem = os.ToString(),
            codecs,
            playback = new
            {
                volume = DeviceStorageService.Get(PreferenceKeys.PLAYER_VOLUME),
                playbackRate = DeviceStorageService.Get(PreferenceKeys.PLAYER_PLAYBACK_RATE),
                muted = DeviceStorageService.Get(PreferenceKeys.PLAYER_IS_MUTED),
                adaptiveCrossfade = DeviceStorageService.Get(PreferenceKeys.PLAYER_ADAPTIVE_CROSSFADE),
                crossfadeSeconds = DeviceStorageService.Get(PreferenceKeys.PLAYER_CROSSFADE_DURATION),
                loudness = DeviceStorageService.Get(PreferenceKeys.LOUDNESS_ENABLED),
                loudnessTargetLufs = DeviceStorageService.Get(PreferenceKeys.LOUDNESS_TARGET_LUFS),
                equalizer = DeviceStorageService.Get(PreferenceKeys.EQ_ENABLED),
                streamingQualityWifi = DeviceStorageService.Get(PreferenceKeys.STREAMING_QUALITY_WIFI),
                streamingQualityMobile = DeviceStorageService.Get(PreferenceKeys.STREAMING_QUALITY_MOBILE),
                audioPassthrough = DeviceStorageService.Get(PreferenceKeys.VIDEO_AUDIO_PASSTHROUGH),
                exoBuffer = DeviceStorageService.Get(PreferenceKeys.VIDEO_EXO_BUFFER),
                hdmiAutoFrameRate = DeviceStorageService.Get(PreferenceKeys.VIDEO_HDMI_AFR),
                dolbyVisionDecode = DeviceStorageService.Get(PreferenceKeys.VIDEO_DV_DECODE),
                externalPlayer = DeviceStorageService.Get(PreferenceKeys.VIDEO_MPC_ENABLED),
                skipBackSeconds = DeviceStorageService.Get(PreferenceKeys.SKIP_BACK_SECONDS),
                skipForwardSeconds = DeviceStorageService.Get(PreferenceKeys.SKIP_FORWARD_SECONDS),
                videoSkipBackSeconds = DeviceStorageService.Get(PreferenceKeys.VIDEO_SKIP_BACK_SECONDS),
                videoSkipForwardSeconds = DeviceStorageService.Get(PreferenceKeys.VIDEO_SKIP_FORWARD_SECONDS),
                autoplay = DeviceStorageService.Get(PreferenceKeys.AUTOPLAY_ENABLED),
                keepScreenOn = DeviceStorageService.Get(PreferenceKeys.KEEP_SCREEN_ON)
            }
        });

        string? playback = null;
        if (_includePlayback)
        {
            var source = PlayerService.Source;
            playback = JsonSerializer.Serialize(new
            {
                audio = AudioPlayer.CurrentTrack is not null,
                sessionId = PlaybackDiagnostic.Hash(key, source?.StreamSessionId),
                mediaId = PlaybackDiagnostic.Hash(key, source?.MediaId),
                indexedFileId = PlaybackDiagnostic.Hash(key, source?.IndexedFileId),
                mimeType = source?.MimeType,
                mode = source?.StreamDecision?.Mode.ToString(),
                reason = source?.StreamDecision?.Reason.ToString(),
                sourceVideoCodec = source?.StreamDecision?.SourceVideoCodec,
                streamVideoCodec = source?.StreamDecision?.StreamVideoCodec,
                sourceAudioCodec = source?.StreamDecision?.SourceAudioCodec,
                streamAudioCodec = source?.StreamDecision?.StreamAudioCodec,
                sourceResolution = source?.StreamDecision?.SourceResolution,
                streamResolution = source?.StreamDecision?.StreamResolution,
                bitrate = source?.StreamDecision?.Bitrate,
                positionSeconds = PlayerService.CurrentTime,
                durationSeconds = PlayerService.Duration,
                state = PlayerService.PlaybackState.ToString()
            });
        }

        return new ClientDiagnosticReportPayload
        {
            ClientVersion = DisplayVersion(_clientVersion),
            Platform = DeviceService.GetClientType().ToString(),
            OperatingSystem = os.ToString(),
            Locale = System.Globalization.CultureInfo.CurrentUICulture.Name,
            Screen = screen,
            ConfigJson = DiagnosticRedactor.Redact(config, key),
            ClientLog = DiagnosticRedactor.Redact(await Log.ReadAsync(), key),
            AuthLog = DiagnosticRedactor.Redact(ExtraLogs.ReadAuthLog(), key),
            JsExceptionsLog = DiagnosticRedactor.Redact(ExtraLogs.ReadJsExceptionsLog(), key),
            PlaybackJson = playback is null ? null : DiagnosticRedactor.Redact(playback, key),
            IncludesPlayback = _includePlayback,
            DeviceId = deviceId
        };
    }

    private static string DisplayVersion(string? version)
    {
        if (string.IsNullOrEmpty(version))
            return "unknown";

        var plus = version.IndexOf('+');
        return plus > 0 ? version[..plus] : version;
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

    private async Task ClearAllPreferencesAsync()
    {
        if (_clearingPreferences)
            return;

        var confirmed = await DialogService.ShowMessageBoxAsync(
            L["ClearAllPreferencesTitle"],
            L["ClearAllPreferencesMessage"],
            yesText: L["ClearAllPreferences"],
            cancelText: S["Cancel"]);

        if (confirmed is not true)
            return;

        _clearingPreferences = true;
        try
        {
            DeviceStorageService.ClearAllPreferences();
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
