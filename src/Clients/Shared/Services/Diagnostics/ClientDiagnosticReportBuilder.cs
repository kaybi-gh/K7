using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using K7.Clients.Shared.Serialization;
using K7.Clients.Shared.Interfaces;
using K7.Shared;
using K7.Shared.Diagnostics;
using K7.Shared.Dtos.Diagnostics;
using K7.Shared.Interfaces;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.Services.Diagnostics;

/// <summary>
/// Builds the client diagnostic report: device, settings, logs and, when asked, what is
/// playing. Everything is redacted with the key of the server before it leaves the device.
/// The device settings page and the problem report dialog both send it.
/// </summary>
public interface IClientDiagnosticReportBuilder
{
    /// <summary>The key the report is redacted with, asked to the server once. Null when it cannot be read.</summary>
    Task<string?> GetRedactionKeyAsync(CancellationToken cancellationToken = default);

    /// <summary>The report, ready to send. <paramref name="serverVersion"/> is asked to the server when null.</summary>
    Task<ClientDiagnosticReportPayload> BuildAsync(
        bool includePlayback, string? redactionKey, string? serverVersion = null, CancellationToken cancellationToken = default);

    /// <summary>Builds the report with what is playing, sends it to the server to keep, and returns its id.</summary>
    Task<Guid> StoreAsync(CancellationToken cancellationToken = default);
}

public sealed class ClientDiagnosticReportBuilder(
    IDeviceService deviceService,
    IDeviceStorageService deviceStorage,
    IJSRuntime jsRuntime,
    IDiagnosticsService diagnostics,
    IClientDiagnosticLog log,
    IDiagnosticExtraLogs extraLogs,
    IPlayerService playerService,
    IAudioPlayerService audioPlayer,
    IServerInfoService serverInfo) : IClientDiagnosticReportBuilder
{
    /// <summary>The version of the client, as the assembly carries it.</summary>
    public static string ClientVersion { get; } =
        typeof(ClientDiagnosticReportBuilder).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? "unknown";

    public async Task<string?> GetRedactionKeyAsync(CancellationToken cancellationToken = default)
    {
        var key = log.RedactionKey;
        if (!string.IsNullOrEmpty(key))
            return key;

        try
        {
            key = await diagnostics.GetDiagnosticRedactionKeyAsync(cancellationToken);
            log.SetRedactionKey(key);
            return key;
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    public async Task<Guid> StoreAsync(CancellationToken cancellationToken = default)
    {
        var key = await GetRedactionKeyAsync(cancellationToken);
        var payload = await BuildAsync(includePlayback: true, key, cancellationToken: cancellationToken);
        payload.Store = true;
        return await diagnostics.StoreDiagnosticReportAsync(payload, cancellationToken);
    }

    public async Task<ClientDiagnosticReportPayload> BuildAsync(
        bool includePlayback, string? redactionKey, string? serverVersion = null, CancellationToken cancellationToken = default)
    {
        var key = redactionKey;
        serverVersion ??= await ReadServerVersionAsync(cancellationToken);
        var codecs = await deviceService.GetDeviceCodecSummaryAsync();
        var os = await deviceService.GetOperatingSystemAsync();
        var screen = "0x0";
        try
        {
            screen = await jsRuntime.InvokeAsync<string>("K7.diagnosticScreen", cancellationToken) ?? screen;
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Screen size is optional.
        }

        Guid? deviceId = Guid.TryParse(deviceService.GetDeviceId(), out var parsed) ? parsed : null;
        var config = new JsonObject
        {
            ["serverVersion"] = DisplayVersion(serverVersion),
            ["clientType"] = deviceService.GetClientType().ToString(),
            ["operatingSystem"] = os.ToString(),
            ["codecs"] = JsonSerializer.SerializeToNode(codecs, ClientJsonContext.Default.DeviceCodecSummaryDto),
            // Same defaults as where each setting is read: an untouched one must not look turned off.
            ["playback"] = new JsonObject
            {
                ["volume"] = deviceStorage.Get(PreferenceKeys.PLAYER_VOLUME, 1),
                ["playbackRate"] = deviceStorage.Get(PreferenceKeys.PLAYER_PLAYBACK_RATE, 1),
                ["muted"] = deviceStorage.Get(PreferenceKeys.PLAYER_IS_MUTED),
                ["adaptiveCrossfade"] = deviceStorage.Get(PreferenceKeys.PLAYER_ADAPTIVE_CROSSFADE, true),
                ["crossfadeSeconds"] = deviceStorage.Get(PreferenceKeys.PLAYER_CROSSFADE_DURATION, 6.0),
                ["loudness"] = deviceStorage.Get(PreferenceKeys.LOUDNESS_ENABLED, true),
                ["loudnessTargetLufs"] = deviceStorage.Get(PreferenceKeys.LOUDNESS_TARGET_LUFS, -14.0),
                ["equalizer"] = deviceStorage.Get(PreferenceKeys.EQ_ENABLED),
                ["streamingQualityWifi"] = deviceStorage.Get(PreferenceKeys.STREAMING_QUALITY_WIFI),
                ["streamingQualityMobile"] = deviceStorage.Get(PreferenceKeys.STREAMING_QUALITY_MOBILE),
                ["audioPassthrough"] = deviceStorage.Get(PreferenceKeys.VIDEO_AUDIO_PASSTHROUGH, true),
                ["exoBuffer"] = deviceStorage.Get(PreferenceKeys.VIDEO_EXO_BUFFER),
                ["hdmiAutoFrameRate"] = deviceStorage.Get(PreferenceKeys.VIDEO_HDMI_AFR),
                ["dolbyVisionDecode"] = deviceStorage.Get(PreferenceKeys.VIDEO_DV_DECODE),
                ["externalPlayer"] = deviceStorage.Get(PreferenceKeys.VIDEO_MPC_ENABLED),
                ["skipBackSeconds"] = deviceStorage.Get(PreferenceKeys.SKIP_BACK_SECONDS, 5),
                ["skipForwardSeconds"] = deviceStorage.Get(PreferenceKeys.SKIP_FORWARD_SECONDS, 5),
                ["videoSkipBackSeconds"] = deviceStorage.Get(PreferenceKeys.VIDEO_SKIP_BACK_SECONDS, 10),
                ["videoSkipForwardSeconds"] = deviceStorage.Get(PreferenceKeys.VIDEO_SKIP_FORWARD_SECONDS, 10),
                ["autoplay"] = deviceStorage.Get(PreferenceKeys.AUTOPLAY_ENABLED, true),
                ["keepScreenOn"] = deviceStorage.Get(PreferenceKeys.KEEP_SCREEN_ON)
            }
        }.ToJsonString();

        string? playback = null;
        if (includePlayback)
        {
            var source = playerService.Source;
            playback = new JsonObject
            {
                ["audio"] = audioPlayer.CurrentTrack is not null,
                ["sessionId"] = PlaybackDiagnostic.Hash(key, source?.StreamSessionId),
                ["mediaId"] = PlaybackDiagnostic.Hash(key, source?.MediaId),
                ["indexedFileId"] = PlaybackDiagnostic.Hash(key, source?.IndexedFileId),
                ["mimeType"] = source?.MimeType,
                ["mode"] = source?.StreamDecision?.Mode.ToString(),
                ["reason"] = source?.StreamDecision?.Reason.ToString(),
                ["sourceVideoCodec"] = source?.StreamDecision?.SourceVideoCodec,
                ["streamVideoCodec"] = source?.StreamDecision?.StreamVideoCodec,
                ["sourceAudioCodec"] = source?.StreamDecision?.SourceAudioCodec,
                ["streamAudioCodec"] = source?.StreamDecision?.StreamAudioCodec,
                ["sourceResolution"] = source?.StreamDecision?.SourceResolution,
                ["streamResolution"] = source?.StreamDecision?.StreamResolution,
                ["bitrate"] = source?.StreamDecision?.Bitrate,
                ["positionSeconds"] = playerService.CurrentTime,
                ["durationSeconds"] = playerService.Duration,
                ["state"] = playerService.PlaybackState.ToString()
            }.ToJsonString();
        }

        return new ClientDiagnosticReportPayload
        {
            ClientVersion = DisplayVersion(ClientVersion),
            Platform = deviceService.GetClientType().ToString(),
            OperatingSystem = os.ToString(),
            Locale = System.Globalization.CultureInfo.CurrentUICulture.Name,
            Screen = screen,
            ConfigJson = DiagnosticRedactor.Redact(config, key),
            ClientLog = DiagnosticRedactor.Redact(await log.ReadAsync(cancellationToken), key),
            AuthLog = DiagnosticRedactor.Redact(extraLogs.ReadAuthLog(), key),
            JsExceptionsLog = DiagnosticRedactor.Redact(extraLogs.ReadJsExceptionsLog(), key),
            PlaybackJson = playback is null ? null : DiagnosticRedactor.Redact(playback, key),
            IncludesPlayback = includePlayback,
            DeviceId = deviceId
        };
    }

    /// <summary>A version without its build part.</summary>
    public static string DisplayVersion(string? version)
    {
        if (string.IsNullOrEmpty(version))
            return "unknown";

        var plus = version.IndexOf('+');
        return plus > 0 ? version[..plus] : version;
    }

    private async Task<string?> ReadServerVersionAsync(CancellationToken cancellationToken)
    {
        try
        {
            return (await serverInfo.GetAboutInfoAsync(cancellationToken))?.ServerVersion;
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // The version stays unknown when the server cannot be reached.
            return null;
        }
    }
}
