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
}

public enum CastTransportCommand
{
    Play,
    Pause,
    Stop
}

public sealed record CastMediaStatus(string State, double Position, double Duration, double Volume);
