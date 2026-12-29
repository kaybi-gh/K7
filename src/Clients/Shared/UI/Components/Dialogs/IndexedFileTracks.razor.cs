using System.Globalization;
using K7.Clients.Shared.Helpers;
using K7.Shared;
using K7.Shared.Dtos.Entities.Metadatas.Files;
using K7.Shared.Dtos.Entities.Metadatas.Files.Tracks;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Dialogs;

public partial class IndexedFileTracks
{
    [Parameter, EditorRequired] public VideoFileMetadataDto Metadata { get; set; } = default!;

    private IEnumerable<(string Title, IReadOnlyList<TrackLine> Tracks)> GetParts()
    {
        if (Metadata.VideoTracks.Count > 0)
            yield return (L["VideoTracks"], [.. Metadata.VideoTracks.Select(GetLine)]);
        if (Metadata.AudioTracks.Count > 0)
            yield return (L["AudioTracks"], [.. Metadata.AudioTracks.Select(GetLine)]);
        if (Metadata.SubtitleTracks.Count > 0)
            yield return (L["SubtitleTracks"], [.. Metadata.SubtitleTracks.Select(GetLine)]);
    }

    private TrackLine GetLine(VideoFileTrackDto track) => new(
        track.Index,
        $"{track.Width} x {track.Height}",
        JoinParts(
            JoinWords(NativePlaybackStatsFormatting.ShortCodec(track.Codec), track.Profile, GetLevel(track)),
            track.BitDepth is { } bitDepth ? string.Format(L["BitDepthValue"], bitDepth) : null,
            track.PixelFormat,
            track.FrameRate is > 0 ? string.Format(CultureInfo.CurrentCulture, "{0:0.##} fps", track.FrameRate) : null),
        "");

    private TrackLine GetLine(AudioFileTrackDto track) => new(
        track.Index,
        GetName(track.Language, track.Name),
        JoinParts(
            JoinWords(NativePlaybackStatsFormatting.ShortCodec(track.Codec), track.Profile),
            GetChannels(track),
            track.SampleRateHz is { } rate ? string.Format(CultureInfo.CurrentCulture, "{0:0.#} kHz", rate / 1000d) : null),
        track.IsDefault ? L["DefaultTrack"].Value : "");

    private TrackLine GetLine(SubtitleFileTrackDto track) => new(
        track.Index,
        GetName(track.Language, track.Name),
        GetSubtitleFormat(track.Codec),
        JoinParts(
            track.IsForced ? L["ForcedTrack"].Value : null,
            track.IsDefault ? L["DefaultTrack"].Value : null));

    /// <summary>The level as it is written on a release (4.1): the file has it times 30 or times 10.</summary>
    private static string? GetLevel(VideoFileTrackDto track)
    {
        if (track.Level <= 0)
            return null;

        var divisor = NativePlaybackStatsFormatting.ShortCodec(track.Codec) switch
        {
            "HEVC" => 30d,
            "AVC" => 10d,
            _ => 0d
        };
        return divisor > 0 ? (track.Level / divisor).ToString("0.0", CultureInfo.InvariantCulture) : null;
    }

    private static string? GetChannels(AudioFileTrackDto track) => track switch
    {
        { Channels: 1 } => "1.0",
        { Channels: 2 } => "2.0",
        // "5.1(side)" only says where the speakers stand.
        { ChannelLayout: { Length: > 0 } layout } => layout.Split('(')[0],
        { Channels: > 0 } => $"{track.Channels} ch",
        _ => null
    };

    private static string GetSubtitleFormat(string? codec) => codec?.ToLowerInvariant() switch
    {
        null or "" => "",
        "subrip" => "SRT",
        "webvtt" => "WebVTT",
        "mov_text" => "TX3G",
        "hdmv_pgs_subtitle" => "PGS",
        "dvd_subtitle" => "VobSub",
        "dvb_subtitle" => "DVB",
        _ => codec.ToUpperInvariant()
    };

    /// <summary>Some files give the code of the language as the name of the track: nothing to add.</summary>
    private string GetName(string? language, string? name) => JoinParts(
        GetLanguage(language),
        LanguageNormalizer.IsUndetermined(name) || string.Equals(name, language, StringComparison.OrdinalIgnoreCase) ? null : name);

    private string GetLanguage(string? code) =>
        string.IsNullOrWhiteSpace(code) || LanguageNormalizer.IsUndetermined(code) ? L["UnknownLanguage"] : SupportedLanguages.GetDisplayLabel(code);

    private static string JoinWords(params string?[] parts) => Join(" ", parts);

    private static string JoinParts(params string?[] parts) => Join(", ", parts);

    private static string Join(string separator, string?[] parts) =>
        string.Join(separator, parts.Where(part => !string.IsNullOrWhiteSpace(part)).Distinct());

    private sealed record TrackLine(int Index, string Name, string Detail, string Use);
}
