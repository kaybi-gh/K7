using K7.Clients.Shared.Models;
using K7.Shared.Diagnostics;
using Microsoft.Extensions.Logging;

namespace K7.Clients.Shared.Services.Diagnostics;

public static class PlaybackDiagnostic
{
    public static void Note(IClientDiagnosticLog log, string kind, PlayerSource? source, string? detail = null)
    {
        var decision = source?.StreamDecision;
        var key = log.RedactionKey;
        var message =
            "playback "
            + kind
            + " mode="
            + (decision?.Mode.ToString() ?? "unknown")
            + " reason="
            + (decision?.Reason.ToString() ?? "none")
            + " mime="
            + (source?.MimeType ?? "")
            + " video="
            + decision?.SourceVideoCodec
            + "->"
            + decision?.StreamVideoCodec
            + " audio="
            + decision?.SourceAudioCodec
            + "->"
            + decision?.StreamAudioCodec
            + " resolution="
            + decision?.SourceResolution
            + "->"
            + decision?.StreamResolution
            + " bitrate="
            + decision?.Bitrate
            + " session="
            + Hash(key, source?.StreamSessionId)
            + " file="
            + Hash(key, source?.IndexedFileId);

        if (!string.IsNullOrWhiteSpace(detail))
            message += " " + detail;

        log.Write(LogLevel.Information, "K7.Playback", message, null);
    }

    public static string? Hash(string? key, Guid? id) =>
        id is null ? null : DiagnosticRedactor.Token("id", id.Value.ToString("N"), key);
}
