using System.Globalization;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Discovery;

/// <summary>
/// The reminder of the quotas on the Discover page, a chip per quota with its detail on hover,
/// focus or touch, for the tab shown: movies, series (counted in
/// seasons), or music (albums and artists, each its own quota). Read from
/// <see cref="DiscoveryAvailabilityDto.Quotas"/>, which is empty for an administrator, an account
/// without limits, or with requests off: nothing shows then.
/// </summary>
public partial class DiscoverQuotaReminder
{
    // The detail of a chip is named by an id of its own, so the chip can point at it.
    private readonly string _id = $"discover-quota-{Guid.NewGuid():N}";

    /// <summary>Where the account stands against each of its quotas.</summary>
    [Parameter] public IReadOnlyList<MediaRequestQuotaStatusDto> Quotas { get; set; } = [];

    /// <summary>The tab: <see cref="MediaType.MusicAlbum"/> stands for the music.</summary>
    [Parameter] public MediaType Kind { get; set; }

    /// <summary>A class of the page for the reminder, to place it in its bar.</summary>
    [Parameter] public string? Class { get; set; }

    private IReadOnlyList<MediaRequestQuotaStatusDto> Shown =>
        [.. Quotas.Where(q => q.Limit > 0 && OfTab(q.MediaType))];

    private bool OfTab(MediaType mediaType) => Kind switch
    {
        MediaType.MusicAlbum or MediaType.MusicArtist => mediaType is MediaType.MusicAlbum or MediaType.MusicArtist,
        _ => mediaType == Kind
    };

    /// <summary>The share of the quota left, 0 to 100: the bar empties as requests are sent.</summary>
    public static double Percent(MediaRequestQuotaStatusDto quota) =>
        quota.Limit <= 0 ? 0 : Math.Clamp(quota.Remaining * 100.0 / quota.Limit, 0, 100);

    private string Label(MediaRequestQuotaStatusDto quota) =>
        string.Format(CultureInfo.CurrentCulture, L[$"Left{Key(quota.MediaType)}"], quota.Remaining, quota.Limit);

    private string Period(MediaRequestQuotaStatusDto quota) =>
        string.Format(CultureInfo.CurrentCulture, L["Period"], quota.Days);

    private static string Icon(MediaType mediaType) => mediaType switch
    {
        MediaType.Serie => Phosphor.Television,
        MediaType.MusicAlbum => Phosphor.VinylRecord,
        MediaType.MusicArtist => Phosphor.MicrophoneStage,
        _ => Phosphor.FilmSlate
    };

    // Only when something is used: the oldest counted request then gives its share back.
    private string? NextReturn(MediaRequestQuotaStatusDto quota) =>
        quota.Remaining < quota.Limit && quota.NextReturnAt is { } at
            ? string.Format(CultureInfo.CurrentCulture, L["NextReturn"], at.ToLocalTime())
            : null;

    private static string Key(MediaType mediaType) => mediaType switch
    {
        MediaType.Serie => "Serie",
        MediaType.MusicAlbum => "Album",
        MediaType.MusicArtist => "Artist",
        _ => "Movie"
    };
}
