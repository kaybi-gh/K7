namespace K7.Server.Domain.Enums;

/// <summary>Where a native app was installed from.</summary>
public enum DeviceInstallSource
{
    Unknown,
    GooglePlay,
    AmazonAppstore,
    Sideload,
    Flatpak,
    Other
}
