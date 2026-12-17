using K7.Shared;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Entities.Metadatas.Files.Tracks;

namespace K7.Clients.Shared.Helpers;

/// <summary>Tracks of a file as the remote control lists them.</summary>
public static class RemoteTrackInfoMapping
{
    public static RemoteTrackInfoDto ToRemoteTrackInfo(this AudioFileTrackDto track) => new()
    {
        Index = track.Index,
        Label = AudioTrackDisplayHelper.FormatLabel(track),
        Language = track.Language,
        Name = track.Name,
        Codec = track.Codec,
        ChannelLayout = track.ChannelLayout
    };

    public static RemoteTrackInfoDto ToRemoteTrackInfo(this SubtitleFileTrackDto track) => new()
    {
        Index = track.Index,
        Label = track.Name ?? track.Language ?? $"Subtitle {track.Index}",
        Language = track.Language,
        Name = track.Name,
        Codec = track.Codec,
        IsForced = track.IsForced,
        IsHearingImpaired = track.IsHearingImpaired
    };
}
