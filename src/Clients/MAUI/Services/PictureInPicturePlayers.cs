using CommunityToolkit.Maui.Views;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.MAUI.Services;

/// <summary>
/// Hands the video <see cref="MediaElement"/> to the host that needs the platform player.
/// Apple picture-in-picture is built on the toolkit <c>AVPlayerViewController</c>.
/// </summary>
internal static class PictureInPicturePlayers
{
    public static void Attach(MediaElement player)
    {
#if IOS || MACCATALYST
        if (IPlatformApplication.Current?.Services.GetService<IPictureInPictureService>() is ApplePictureInPictureService apple)
            apple.Attach(player);
#else
        _ = player;
#endif
    }
}
