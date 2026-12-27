using K7.Clients.Shared.Interfaces;

namespace K7.Clients.Shared.Helpers;

/// <summary>
/// A volume picked by someone, as opposed to one restored or sent with a playback: moving it brings
/// the sound back.
/// </summary>
public static class UserVolumeExtensions
{
    public static void SetUserVolume(this IAudioPlayerService player, double volume)
    {
        player.SetVolume(volume);

        if (player.IsMuted && volume > 0)
            player.Unmute();
    }

    public static void SetUserVolume(this IPlayerService player, double volume)
    {
        player.SetVolume(volume);

        if (player.IsMuted && volume > 0)
            player.Unmute();
    }
}
