using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Pages.Admin.Panels;
using K7.Server.Domain.Enums;
using K7.Shared;
using K7.Shared.Dtos;
using K7.Shared.Enums;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.SignalR.Client;

namespace K7.Clients.Shared.UI.Pages.Admin.Components;

public partial class AdminActiveStreamsSection : IDisposable
{
    private IReadOnlyList<ActiveStreamDto>? _streams;
    private ActiveStreamDto? _selectedStream;
    private bool _loading = true;
    private bool _federationEnabled;

    protected override async Task OnInitializedAsync()
    {
        HubClient.ActiveStreamsUpdated += OnActiveStreamsUpdated;
        HubClient.ConnectionStateChanged += OnHubConnectionStateChanged;

        await Task.WhenAll(RefreshStreamsAsync(), LoadFederationFlagAsync());
    }

    private async Task LoadFederationFlagAsync()
    {
        try
        {
            var flags = await ServerPreferencesService.GetServerFeatureFlagsAsync();
            _federationEnabled = flags.FederationEnabled;
        }
        catch
        {
            _federationEnabled = false;
        }
    }

    private void OnHubConnectionStateChanged(HubConnectionState state)
    {
        if (state == HubConnectionState.Connected)
            _ = RefreshStreamsAsync();
    }

    private async Task RefreshStreamsAsync()
    {
        await FetchStreamsAsync();

        try
        {
            await HubClient.JoinAdminStreamsGroupAsync(this);
        }
        catch
        {
        }

        await InvokeAsync(StateHasChanged);
    }

    private void OnActiveStreamsUpdated(IReadOnlyList<ActiveStreamDto> streams)
    {
        InvokeAsync(() =>
        {
            _streams = streams;
            _loading = false;

            if (_selectedStream is not null)
            {
                _selectedStream = streams.FirstOrDefault(s => s.ConnectionId == _selectedStream.ConnectionId);
            }

            StateHasChanged();
        });
    }

    private async Task FetchStreamsAsync()
    {
        _loading = _streams is null;

        try
        {
            _streams = await K7ServerService.GetActiveStreamsAsync();
        }
        catch
        {
            _streams = null;
        }

        _loading = false;
    }

    private void OnStreamSelected(ActiveStreamDto stream)
    {
        _selectedStream = _selectedStream?.ConnectionId == stream.ConnectionId ? null : stream;
    }

    private void CloseDetail()
    {
        _selectedStream = null;
    }

    private StreamDetailModel BuildDetailModel(ActiveStreamDto stream)
    {
        var sd = stream.StreamDecision;
        var hasStream = sd is not null;
        var isFederationOriginSide = string.Equals(stream.DeviceType, "Federation", StringComparison.Ordinal);
        var isLocalCompute = stream.FederatedPlaybackExecution switch
        {
            null => true,
            FederatedPlaybackExecution.Peer => !isFederationOriginSide,
            FederatedPlaybackExecution.Origin => isFederationOriginSide,
            _ => true
        };

        var isSubtitleBurnIn = isLocalCompute
            && (sd is { IsSubtitleBurnIn: true }
                || sd?.Reason.HasFlag(TranscodeReason.SubtitlesBurnIn) == true);

        var videoIsTranscoded = isLocalCompute
            && (isSubtitleBurnIn
                || sd?.Mode == PlaybackMode.Transcode
                || sd?.Reason.HasFlag(TranscodeReason.ResolutionNotSupported) == true
                || sd?.Reason.HasFlag(TranscodeReason.QualityDownscale) == true
                || HasResolutionDownscale(sd)
                || (sd?.SourceVideoCodec is not null
                    && sd.StreamVideoCodec is not null
                    && !string.Equals(sd.SourceVideoCodec, sd.StreamVideoCodec, StringComparison.OrdinalIgnoreCase)));
        var audioIsTranscoded = isLocalCompute
            && sd?.SourceAudioCodec is not null
            && sd.StreamAudioCodec is not null
            && !string.Equals(sd.SourceAudioCodec, sd.StreamAudioCodec, StringComparison.OrdinalIgnoreCase);

        string? modeLabel = null;
        string? modeBadgeVariant = null;
        if (hasStream)
        {
            if (!isLocalCompute || sd!.Mode == PlaybackMode.Direct)
            {
                modeLabel = "Direct";
                modeBadgeVariant = "direct";
            }
            else if (videoIsTranscoded || audioIsTranscoded || sd.Mode == PlaybackMode.Transcode)
            {
                modeLabel = "Transcode";
                modeBadgeVariant = "transcode";
            }
            else
            {
                modeLabel = "Transmux";
                modeBadgeVariant = "transmux";
            }
        }

        string? executionLabel = stream.FederatedPlaybackExecution switch
        {
            FederatedPlaybackExecution.Peer when isFederationOriginSide =>
                string.Format(L["ExecutionOnPeer"].Value, stream.DeviceName ?? L["Peer"].Value),
            FederatedPlaybackExecution.Peer => L["ExecutionHere"].Value,
            FederatedPlaybackExecution.Origin when isFederationOriginSide => L["ExecutionHere"].Value,
            FederatedPlaybackExecution.Origin => L["ExecutionOnOrigin"].Value,
            _ => null
        };

        string? stateLabel = stream.State switch
        {
            (int)PlaybackState.Playing => L["Playing"].Value,
            (int)PlaybackState.Paused => L["Paused"].Value,
            (int)PlaybackState.Buffering => L["Buffering"].Value,
            _ => null
        };
        string? stateVariant = stream.State switch
        {
            (int)PlaybackState.Playing => "success",
            (int)PlaybackState.Paused => "warning",
            (int)PlaybackState.Buffering => "warning",
            _ => null
        };

        return new StreamDetailModel
        {
            MediaTitle = stream.MediaTitle,
            MediaType = stream.MediaType,
            Status = stateLabel,
            StatusVariant = stateVariant,
            StartedAt = stream.StartedAt,
            DurationDisplay = string.Equals(stream.DeviceClient, "External", StringComparison.OrdinalIgnoreCase)
                && !stream.HasPlaybackProgress
                ? FormatTime(stream.Duration)
                : $"{FormatTime(stream.Position)} / {FormatTime(stream.Duration)}",
            UserName = SystemUserLabel.ForName(stream.UserName, S),
            SharedProfileName = stream.SharedProfileName,
            DeviceName = stream.DeviceName,
            DeviceClient = FormatDeviceClient(stream.DeviceClient),
            HasStreamDetails = hasStream,
            ModeLabel = modeLabel,
            ModeBadgeVariant = modeBadgeVariant,
            ExecutionLabel = executionLabel,
            VideoDecision = videoIsTranscoded ? "Transcode" : "Direct",
            AudioDecision = audioIsTranscoded ? "Transcode" : "Direct",
            SourceVideoCodec = sd?.SourceVideoCodec,
            SourceAudioCodec = sd?.SourceAudioCodec,
            StreamVideoCodec = sd?.StreamVideoCodec,
            StreamAudioCodec = sd?.StreamAudioCodec,
            Resolution = sd?.SourceResolution is not null
                && sd.StreamResolution is not null
                && !string.Equals(sd.SourceResolution, sd.StreamResolution, StringComparison.OrdinalIgnoreCase)
                ? $"{sd.SourceResolution} -> {sd.StreamResolution}"
                : sd?.StreamResolution ?? sd?.SourceResolution,
            TranscodeReason = sd?.Reason is not null and not TranscodeReason.None ? FormatReason(sd.Reason) : null,
            Bitrate = sd?.Bitrate is > 0 ? FormatBitrate(sd.Bitrate.Value) : null,
            VideoEncoder = isLocalCompute ? sd?.VideoEncoder : null,
            IsHardwareAccelerated = isLocalCompute ? sd?.IsHardwareAccelerated : null,
            AudioEncoder = isLocalCompute ? sd?.AudioEncoder : null,
            AudioTrackLanguage = sd?.AudioTrackLanguage,
            AudioTrackTitle = sd?.AudioTrackTitle,
            AudioChannelLayout = sd?.AudioChannelLayout,
            SubtitleTrackLanguage = sd?.SubtitleTrackLanguage,
            SubtitleTrackTitle = sd?.SubtitleTrackTitle,
            IsSubtitleBurnIn = isSubtitleBurnIn
        };
    }

    private static string FormatTime(double totalSeconds)
    {
        var ts = TimeSpan.FromSeconds(totalSeconds);
        return ts.TotalHours >= 1
            ? ts.ToString(@"h\:mm\:ss")
            : ts.ToString(@"m\:ss");
    }

    private string? FormatDeviceClient(string? client) => client switch
    {
        "External" => L["ClientExternal"],
        "Native" => L["ClientNative"],
        "Web" => L["ClientWeb"],
        _ => client
    };

    private static string FormatBitrate(int bitrate)
    {
        return bitrate >= 1000
            ? $"{bitrate / 1000.0:0.#} Mbps"
            : $"{bitrate} Kbps";
    }

    private static bool HasResolutionDownscale(StreamDecisionDto? decision) =>
        decision?.SourceResolution is not null
        && decision.StreamResolution is not null
        && !string.Equals(decision.SourceResolution, decision.StreamResolution, StringComparison.OrdinalIgnoreCase);

    private string FormatReason(TranscodeReason reason)
    {
        var parts = new List<string>();

        if (reason.HasFlag(TranscodeReason.VideoCodecNotSupported))
            parts.Add(L["ReasonVideoCodec"]);
        if (reason.HasFlag(TranscodeReason.AudioCodecNotSupported))
            parts.Add(L["ReasonAudioCodec"]);
        if (reason.HasFlag(TranscodeReason.ContainerNotSupported))
            parts.Add(L["ReasonContainer"]);
        if (reason.HasFlag(TranscodeReason.HlsSegmentsUnavailable))
            parts.Add(L["ReasonHlsSegments"]);
        if (reason.HasFlag(TranscodeReason.SubtitlesBurnIn))
            parts.Add(L["ReasonSubtitles"]);
        if (reason.HasFlag(TranscodeReason.ResolutionNotSupported))
            parts.Add(L["ReasonResolution"]);
        if (reason.HasFlag(TranscodeReason.QualityDownscale))
            parts.Add(L["ReasonQualityDownscale"]);

        return string.Join(", ", parts);
    }

    public void Dispose()
    {
        HubClient.ActiveStreamsUpdated -= OnActiveStreamsUpdated;
        HubClient.ConnectionStateChanged -= OnHubConnectionStateChanged;

        _ = HubClient.LeaveAdminStreamsGroupAsync(this);
    }
}
