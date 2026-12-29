using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Components;

/// <summary>What is known of one playback, running or over, beside the list it comes from.</summary>
public partial class StreamDetailSidebar
{
    [Parameter, EditorRequired] public StreamDetailModel Model { get; set; } = default!;
    [Parameter] public EventCallback OnClose { get; set; }

    private string Subtitle => JoinParts(Model.MediaTypeLabel, Model.MediaDetail);

    private IEnumerable<(string Title, IReadOnlyList<DetailLine> Lines)> GetParts()
    {
        yield return (L["PlaybackInfo"], Keep(
            new(L["Date"], FormatDate(Model.StartedAt)),
            new(L["StoppedAt"], Model.StoppedAt is { } stoppedAt ? FormatDate(stoppedAt) : null),
            new(L["Duration"], Model.DurationDisplay),
            new(L["User"], Model.UserName, Model.SharedProfileName),
            new(L["Device"], Model.DeviceName ?? Model.DeviceClient, GetClient())));

        yield return (L["StreamDetails"], !Model.HasStreamDetails ? [] : Keep(
            new(L["Mode"], GetDecision(Model.Mode), FormatReason(Model.Reason)),
            new(L["Execution"], Model.ExecutionLabel),
            GetVideoLine(),
            GetAudioLine(),
            new(L["Subtitle"], GetTrack(Model.SubtitleTrackLanguage, Model.SubtitleTrackTitle), Model.IsSubtitleBurnIn ? L["BurnIn"].Value : null),
            new(L["Bitrate"], Model.Bitrate)));
    }

    private DetailLine GetVideoLine()
    {
        // A track of music has no picture: "Direct" would say something of nothing.
        if (Model.SourceVideoCodec is null && Model.Resolution is null)
            return new(L["Video"], null);

        var encoder = Model.IsHardwareAccelerated is { } hardware
            ? JoinWords(Model.VideoEncoder, $"({(hardware ? L["Hardware"] : L["Software"])})")
            : Model.VideoEncoder;
        return GetLine(L["Video"], GetCodec(Model.SourceVideoCodec, Model.StreamVideoCodec), Model.Resolution, GetDecision(Model.VideoDecision), encoder);
    }

    private DetailLine GetAudioLine() => GetLine(
        L["Audio"],
        GetCodec(Model.SourceAudioCodec, Model.StreamAudioCodec),
        GetTrack(Model.AudioTrackLanguage, Model.AudioTrackTitle),
        // "5.1(side)" only says where the speakers stand.
        Model.AudioChannelLayout?.Split('(')[0].Trim(),
        GetDecision(Model.AudioDecision),
        Model.AudioEncoder);

    /// <summary>What is known first comes first: without a codec, the next part takes its place.</summary>
    private static DetailLine GetLine(string label, params string?[] parts)
    {
        var known = parts.Where(part => !string.IsNullOrWhiteSpace(part)).ToList();
        return new(label, known.FirstOrDefault(), JoinParts([.. known.Skip(1)]));
    }

    private string? GetClient() =>
        Model.DeviceClient is { } client && Model.DeviceName?.Contains(client, StringComparison.OrdinalIgnoreCase) == false
            ? client
            : null;

    private string? GetDecision(string? decision) => decision switch
    {
        null => null,
        "Direct" => L["ModeDirect"],
        "Transmux" => L["ModeTransmux"],
        "Transcode" => L["ModeTranscode"],
        _ => decision
    };

    private string? GetCodec(string? source, string? stream)
    {
        if (string.IsNullOrWhiteSpace(source))
            return null;

        var from = NativePlaybackStatsFormatting.ShortCodec(source);
        var to = string.IsNullOrWhiteSpace(stream) ? from : NativePlaybackStatsFormatting.ShortCodec(stream);
        return from == to ? from : string.Format(L["Change"], from, to);
    }

    /// <summary>Some files give the language as the name of the track: nothing to add.</summary>
    private static string? GetTrack(string? language, string? title)
    {
        var name = LanguageNormalizer.IsUndetermined(language) ? null : SupportedLanguages.GetDisplayLabel(language!);
        var same = LanguageNormalizer.IsUndetermined(title) || string.Equals(title, language, StringComparison.OrdinalIgnoreCase);
        return JoinParts(name, same ? null : title) is { Length: > 0 } track ? track : null;
    }

    private string FormatReason(TranscodeReason reason)
    {
        var parts = new List<string>();

        if (reason.HasFlag(TranscodeReason.VideoCodecNotSupported))
            parts.Add(L["ReasonVideoCodec"]);
        if (reason.HasFlag(TranscodeReason.AudioCodecNotSupported))
            parts.Add(L["ReasonAudioCodec"]);
        if (reason.HasFlag(TranscodeReason.ContainerNotSupported))
            parts.Add(L["ReasonContainer"]);
        if (reason.HasFlag(TranscodeReason.HlsSegmentsUnavailable))
            parts.Add(L["ReasonHlsSegments"]);
        if (reason.HasFlag(TranscodeReason.SubtitlesBurnIn))
            parts.Add(L["ReasonSubtitles"]);
        if (reason.HasFlag(TranscodeReason.ResolutionNotSupported))
            parts.Add(L["ReasonResolution"]);
        if (reason.HasFlag(TranscodeReason.QualityDownscale))
            parts.Add(L["ReasonQualityDownscale"]);

        return string.Join(", ", parts);
    }

    private string FormatDate(DateTime utc)
    {
        var local = utc.ToLocalTime();
        return $"{PlaybackHistoryFormat.Day(local, DateTime.Now, S)}, {local:t}";
    }

    private static IReadOnlyList<DetailLine> Keep(params DetailLine[] lines) =>
        [.. lines.Where(line => !string.IsNullOrWhiteSpace(line.Value))];

    private static string JoinWords(params string?[] parts) => Join(" ", parts);

    private static string JoinParts(params string?[] parts) => Join(", ", parts);

    private static string Join(string separator, string?[] parts) =>
        string.Join(separator, parts.Where(part => !string.IsNullOrWhiteSpace(part)).Distinct());

    private sealed record DetailLine(string Label, string? Value, string? More = null)
    {
        public string Detail => More ?? "";
    }
}

public sealed record StreamDetailModel
{
    public string? MediaTitle { get; init; }
    /// <summary>Artist, serie and episode code, or year.</summary>
    public string? MediaDetail { get; init; }
    public string? MediaType { get; init; }
    public string? MediaTypeLabel { get; init; }
    public string? MediaUrl { get; init; }
    public string? ImageUrl { get; init; }
    public string? WideImageUrl { get; init; }
    /// <summary>Of a playback that is over, null while it runs.</summary>
    public bool? IsCompleted { get; init; }
    public bool IsSkipped { get; init; }
    /// <summary>What a running playback is doing, and its color: success or warning.</summary>
    public string? Status { get; init; }
    public string? StatusVariant { get; init; }

    public DateTime StartedAt { get; init; }
    public DateTime? StoppedAt { get; init; }
    public string? DurationDisplay { get; init; }

    public string? UserName { get; init; }
    public string? SharedProfileName { get; init; }
    public string? DeviceName { get; init; }
    public string? DeviceClient { get; init; }

    public bool HasStreamDetails { get; init; }
    /// <summary>Direct, Transmux or Transcode, like the two decisions under it.</summary>
    public string? Mode { get; init; }
    public string? ExecutionLabel { get; init; }
    public string? VideoDecision { get; init; }
    public string? AudioDecision { get; init; }
    public string? SourceVideoCodec { get; init; }
    public string? SourceAudioCodec { get; init; }
    public string? StreamVideoCodec { get; init; }
    public string? StreamAudioCodec { get; init; }
    public string? Resolution { get; init; }
    public TranscodeReason Reason { get; init; }
    public string? Bitrate { get; init; }
    public string? VideoEncoder { get; init; }
    public bool? IsHardwareAccelerated { get; init; }
    public string? AudioEncoder { get; init; }

    public string? AudioTrackLanguage { get; init; }
    public string? AudioTrackTitle { get; init; }
    public string? AudioChannelLayout { get; init; }
    public string? SubtitleTrackLanguage { get; init; }
    public string? SubtitleTrackTitle { get; init; }
    public bool IsSubtitleBurnIn { get; init; }
}
