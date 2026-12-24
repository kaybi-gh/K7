using K7.Server.Domain.Enums;

namespace K7.Server.Domain.Common;

/// <summary>
/// The raw install source a native app sends: on Android the package that installed it, on Linux
/// <see cref="Flatpak"/>. The raw value is stored, so a store added here later also names the
/// apps that already sent it.
/// </summary>
public static class AppInstallSources
{
    public const string GooglePlay = "com.android.vending";
    public const string AmazonAppstore = "com.amazon.venezia";
    public const string Flatpak = "flatpak";

    private const int MaxLength = 200;

    /// <summary>System screens that install an APK opened from a browser or a file manager.</summary>
    public static IReadOnlyList<string> PackageInstallers { get; } =
    [
        "com.google.android.packageinstaller",
        "com.android.packageinstaller",
        "com.samsung.android.packageinstaller",
        "com.miui.packageinstaller"
    ];

    /// <summary>Every raw value with a source of its own. Anything else is <see cref="DeviceInstallSource.Other"/>.</summary>
    public static IReadOnlyList<string> Known { get; } =
        [GooglePlay, AmazonAppstore, Flatpak, .. PackageInstallers];

    public static string? Normalize(string? raw)
    {
        var trimmed = raw?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return null;

        return trimmed.Length > MaxLength ? trimmed[..MaxLength] : trimmed;
    }

    public static DeviceInstallSource Classify(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return DeviceInstallSource.Unknown;

        return raw switch
        {
            GooglePlay => DeviceInstallSource.GooglePlay,
            AmazonAppstore => DeviceInstallSource.AmazonAppstore,
            Flatpak => DeviceInstallSource.Flatpak,
            _ when PackageInstallers.Contains(raw) => DeviceInstallSource.Sideload,
            _ => DeviceInstallSource.Other
        };
    }
}
