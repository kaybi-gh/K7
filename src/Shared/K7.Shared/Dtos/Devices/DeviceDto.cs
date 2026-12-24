using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Users;
using OperatingSystem = K7.Server.Domain.Enums.OperatingSystem;

namespace K7.Shared.Dtos.Devices;

public sealed record DeviceDto
{
    public Guid Id { get; init; }
    public string? DeviceUniqueId { get; init; }
    public string? DeviceName { get; init; }
    public ClientType ClientType { get; init; }
    public DeviceType DeviceType { get; init; }
    public OperatingSystem OperatingSystem { get; init; }
    public string? OperatingSystemVersion { get; init; }
    public double DisplayScreenHeight { get; init; }
    public double DisplayScreenWidth { get; init; }
    public double DisplayResolutionHeight { get; init; }
    public double DisplayResolutionWidth { get; init; }
    public NativeDeviceDetailsDto? NativeDeviceDetails { get; init; }
    public WebDeviceDetailsDto? WebDeviceDetails { get; init; }
    public required DevicePlaybackCapabilitiesDto PlaybackCapabilities { get; init; }
    public required IReadOnlyList<LiteUserDto> Users { get; init; }
    public DateTimeOffset LastSeen { get; init; }

    /// <summary>Version of the K7 app. Null for web and external clients, and for apps that predate the field.</summary>
    public string? AppVersion { get; init; }

    /// <summary>Raw install source of the app (the installer package on Android).</summary>
    public string? InstallSource { get; init; }

    /// <summary>The app is older than the server.</summary>
    public bool IsOutdated { get; init; }
}
