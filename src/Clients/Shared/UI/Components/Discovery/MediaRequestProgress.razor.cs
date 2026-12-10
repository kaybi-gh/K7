using K7.Shared.Dtos.Discovery;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Discovery;

public partial class MediaRequestProgress
{
    [Parameter, EditorRequired] public MediaRequestProgressDto Progress { get; set; } = default!;

    /// <summary>The time the remaining duration is counted from. The clock of the device when not set.</summary>
    [Parameter] public DateTimeOffset? Now { get; set; }

    private string StateLabel
    {
        get
        {
            var percent = Progress.Percent is { } value ? (int)Math.Round(Math.Clamp(value, 0, 100)) : (int?)null;
            return Progress.State switch
            {
                MediaRequestProgressStates.Downloading when percent is not null => string.Format(L["DownloadingPercent"], percent),
                MediaRequestProgressStates.Downloading => L["Downloading"],
                MediaRequestProgressStates.Queued => L["Queued"],
                MediaRequestProgressStates.Paused when percent is not null => string.Format(L["PausedPercent"], percent),
                MediaRequestProgressStates.Paused => L["Paused"],
                MediaRequestProgressStates.Warning => L["Warning"],
                MediaRequestProgressStates.Importing => L["Importing"],
                MediaRequestProgressStates.Imported => L["Imported"],
                MediaRequestProgressStates.Waiting when percent is not null => string.Format(L["WaitingPercent"], percent),
                MediaRequestProgressStates.Waiting => L["Waiting"],
                _ when percent is not null => string.Format(L["SearchingPercent"], percent),
                _ => L["Searching"]
            };
        }
    }

    /// <summary>
    /// "8 / 10 episodes, 2 downloading": what a season has, then what it is waiting for when
    /// nothing downloads.
    /// </summary>
    private string SeasonDetail(MediaRequestSeasonProgressDto season)
    {
        var parts = new List<string>();
        if (season.EpisodeCount > 0)
            parts.Add(string.Format(L["SeasonEpisodes"], Math.Min(season.EpisodeFileCount, season.EpisodeCount), season.EpisodeCount));

        if (season.DownloadingCount > 0)
            parts.Add(string.Format(L["SeasonDownloading"], season.DownloadingCount));
        else
        {
            parts.Add(season.State switch
            {
                MediaRequestProgressStates.Imported => L["SeasonComplete"],
                MediaRequestProgressStates.Searching => L["SeasonSearching"],
                MediaRequestProgressStates.Importing => L["Importing"],
                MediaRequestProgressStates.Queued => L["Queued"],
                MediaRequestProgressStates.Paused => L["Paused"],
                MediaRequestProgressStates.Warning => L["Warning"],
                _ => L["SeasonWaiting"]
            });
        }

        return string.Join(", ", parts);
    }

    /// <summary>"in 12 min" or "in 2 h 05": only while something is downloading and the end is ahead.</summary>
    private string? EtaLabel
    {
        get
        {
            if (Progress.State != MediaRequestProgressStates.Downloading || Progress.EstimatedCompletion is not { } end)
                return null;

            var left = end - (Now ?? DateTimeOffset.UtcNow);
            if (left <= TimeSpan.Zero)
                return null;

            if (left < TimeSpan.FromMinutes(1))
                return L["EtaSoon"];

            return left < TimeSpan.FromHours(1)
                ? string.Format(L["EtaMinutes"], (int)Math.Ceiling(left.TotalMinutes))
                : string.Format(L["EtaHours"], (int)left.TotalHours, left.Minutes.ToString("00"));
        }
    }
}
