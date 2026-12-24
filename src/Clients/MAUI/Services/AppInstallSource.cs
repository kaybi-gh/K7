#if LINUX
using K7.Clients.MAUI.Linux;
#endif
using K7.Server.Domain.Common;

namespace K7.Clients.MAUI.Services;

/// <summary>Raw source this app was installed from, see <see cref="AppInstallSources"/>.</summary>
internal static class AppInstallSource
{
    /// <summary>
    /// The installer package on Android, <see cref="AppInstallSources.Flatpak"/> in a Flatpak. Null
    /// where the platform does not say (adb), and on the platforms with a single channel.
    /// </summary>
    public static string? Get()
    {
#if ANDROID
        try
        {
            var context = global::Android.App.Application.Context;
            var packages = context.PackageManager;
            var name = context.PackageName;
            if (packages is null || name is null)
                return null;

            if (System.OperatingSystem.IsAndroidVersionAtLeast(30))
                return packages.GetInstallSourceInfo(name).InstallingPackageName;

#pragma warning disable CA1422, CS0618 // Replaced in API 30, handled above.
            return packages.GetInstallerPackageName(name);
#pragma warning restore CA1422, CS0618
        }
        catch (Exception)
        {
            // Only informative: a device that refuses the lookup must still register.
            return null;
        }
#elif LINUX
        return LinuxPackaging.IsFlatpak() ? AppInstallSources.Flatpak : null;
#else
        return null;
#endif
    }
}
