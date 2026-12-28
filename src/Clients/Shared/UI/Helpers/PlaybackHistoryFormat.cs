using System.Globalization;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Models;
using K7.Shared.Dtos;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>Labels of the lines of a playback history, for an account and for the administration.</summary>
public static class PlaybackHistoryFormat
{
    /// <summary>Today, yesterday, or the day and the month, with the year when it is not this one.</summary>
    public static string Day(DateTime localDate, DateTime localNow, IStringLocalizer<SharedResource> localizer)
    {
        var days = (localNow.Date - localDate.Date).Days;
        return days switch
        {
            0 => localizer["Today"],
            1 => localizer["Yesterday"],
            _ when localDate.Year == localNow.Year => localDate.ToString("d MMM", CultureInfo.CurrentCulture),
            _ => localDate.ToString("d MMM yyyy", CultureInfo.CurrentCulture)
        };
    }

    public static string Duration(double totalSeconds)
    {
        var duration = TimeSpan.FromSeconds(Math.Max(0, totalSeconds));
        if (duration.TotalHours >= 1)
            return $"{(int)duration.TotalHours} h {duration.Minutes:D2}";

        return duration.TotalMinutes >= 1
            ? duration.Seconds == 0 ? $"{duration.Minutes} min" : $"{duration.Minutes} min {duration.Seconds:D2}"
            : $"{duration.Seconds} s";
    }

    /// <summary>What the picture of a line opens: the album of a track, the serie of an episode.</summary>
    public static MediaCardRelatedLink? Parent(PlaybackHistoryItemDto item) =>
        MediaCardRelatedLinks.Build(serieId: item.SerieId, albumId: item.AlbumId).FirstOrDefault();

    /// <summary>What the second line names: the artist of a track, the season of an episode.</summary>
    public static string? DetailUrl(PlaybackHistoryItemDto item) =>
        MediaCardRelatedLinks.Build(item.SerieId, item.SeasonNumber, artistId: item.ArtistId).LastOrDefault()?.Href;

    public static string DeviceIcon(string? deviceType) => deviceType switch
    {
        "Phone" => Phosphor.DeviceMobile,
        "Tablet" => Phosphor.DeviceTablet,
        "TV" => Phosphor.TelevisionSimple,
        "Desktop" => Phosphor.Desktop,
        "Watch" => Phosphor.Watch,
        _ => Phosphor.Devices
    };
}
