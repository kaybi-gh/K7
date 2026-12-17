namespace K7.Clients.Shared.Interfaces;

public interface ICastService
{
    bool IsAvailable { get; }
    bool IsLocalNetworkDenied { get; }

    /// <summary>
    /// True when <see cref="DiscoveredDevices"/> lists the receivers (Android). False when the
    /// platform shows its own picker on <see cref="CastAsync"/> (browser Cast SDK).
    /// </summary>
    bool ListsDevices { get; }
    bool IsCasting { get; }
    IReadOnlyList<CastDeviceInfo> DiscoveredDevices { get; }

    event Action? StateChanged;
    event Action<IReadOnlyList<CastDeviceInfo>>? DevicesDiscovered;
    event Action<CastMediaStatus>? MediaStatusUpdated;

    Task StartDiscoveryAsync();
    Task StopDiscoveryAsync();
    /// <summary>Connects to <see cref="CastMediaRequest.DeviceId"/> when set, then loads the media.
    /// Returns false when no session could be opened or the receiver refused the media.</summary>
    Task<bool> CastAsync(CastMediaRequest request);
    Task StopCastingAsync();
    Task SendTransportCommandAsync(CastTransportCommand command);
    Task SeekAsync(double positionSeconds);
    /// <summary>Receiver volume, from 0 to 1.</summary>
    Task SetVolumeAsync(double volume);

    /// <summary>Shows one of the <see cref="CastMediaRequest.TextTracks"/> of the loaded media,
    /// or hides subtitles when <paramref name="trackId"/> is null. Returns false when the
    /// receiver refused.</summary>
    Task<bool> SetActiveTextTrackAsync(int? trackId);
}

public sealed record CastDeviceInfo(string Id, string Name);

public sealed record CastMediaRequest
{
    public required string StreamUrl { get; init; }
    public required string ContentType { get; init; }
    /// <summary>Receiver to connect to, from <see cref="ICastService.DiscoveredDevices"/>.
    /// Null keeps the current session or lets the platform picker choose.</summary>
    public string? DeviceId { get; init; }
    public string? Title { get; init; }
    public string? Subtitle { get; init; }
    public string? ThumbnailUrl { get; init; }
    public double? Duration { get; init; }
    public double StartPosition { get; init; }
    /// <summary>WebVTT subtitles the receiver can show, all hidden at first.</summary>
    public IReadOnlyList<CastTextTrack> TextTracks { get; init; } = [];
    /// <summary>How the receiver draws the subtitles. Null keeps its default look.</summary>
    public CastTextStyle? TextStyle { get; init; }
}

/// <summary>Subtitle look on the receiver. Colors are #RRGGBBAA, as the Cast protocol expects.</summary>
public sealed record CastTextStyle(
    string ForegroundColor,
    string BackgroundColor,
    CastTextEdge Edge,
    string EdgeColor,
    double FontScale,
    CastTextFont Font);

public enum CastTextEdge
{
    None,
    DropShadow
}

public enum CastTextFont
{
    SansSerif,
    Serif,
    Monospace
}

/// <summary>A side-loaded WebVTT subtitle track. <see cref="Id"/> is positive.</summary>
public sealed record CastTextTrack(int Id, string Url, string? Language, string? Name);

public enum CastTransportCommand
{
    Play,
    Pause,
    Stop
}

public sealed record CastMediaStatus(string State, double Position, double Duration, double Volume);
