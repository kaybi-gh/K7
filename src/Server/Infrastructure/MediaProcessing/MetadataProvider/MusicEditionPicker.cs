using System.Globalization;

namespace K7.Server.Infrastructure.MediaProcessing.MetadataProvider;

/// <summary>One edition of an album: a release of its release group at MusicBrainz.</summary>
/// <param name="Date">As the source gives it: a full day, a month, a year, or nothing.</param>
internal sealed record MusicEdition(string Id, bool Official, string? Date, int TrackCount);

/// <summary>
/// Picks the edition an album stands for, the same one every time: the album as it first came
/// out. It is the edition whose tracks the page of the album lists, and the one a request asks
/// its service to look for.
/// </summary>
internal static class MusicEditionPicker
{
    /// <summary>
    /// Among the official editions that have tracks (any edition when none is official): those
    /// of the first year, then the number of tracks most of them have (the smaller on a tie), so
    /// a lone edition with bonus tracks does not win, then the earliest day, then the identifier.
    /// A date on the first of January is a year the source filled in: it comes after a real day.
    /// </summary>
    public static MusicEdition? Pick(IEnumerable<MusicEdition> editions)
    {
        var withTracks = editions.Where(e => e.TrackCount > 0 && !string.IsNullOrWhiteSpace(e.Id)).ToList();
        var candidates = withTracks.Where(e => e.Official).ToList();
        if (candidates.Count == 0)
            candidates = withTracks;
        if (candidates.Count == 0)
            return null;

        var dated = candidates.Select(e => (Edition: e, Day: ParseDay(e.Date))).ToList();
        var firstYear = dated.Min(d => d.Day.Year);
        var ofFirstYear = dated.Where(d => d.Day.Year == firstYear).ToList();
        var trackCount = ofFirstYear
            .GroupBy(d => d.Edition.TrackCount)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key)
            .First().Key;

        return ofFirstYear
            .Where(d => d.Edition.TrackCount == trackCount)
            .OrderBy(d => d.Day.Rank)
            .ThenBy(d => d.Edition.Id, StringComparer.Ordinal)
            .First().Edition;
    }

    // The year, and where the day stands within it: a known day first, an unknown one last.
    internal static (int Year, int Rank) ParseDay(string? date)
    {
        var text = date?.Trim() ?? string.Empty;
        if (text.Length < 4 || !int.TryParse(text.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var year))
            return (int.MaxValue, int.MaxValue);

        var month = text.Length >= 7 && int.TryParse(text.AsSpan(5, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var m) ? m : 0;
        var day = text.Length >= 10 && int.TryParse(text.AsSpan(8, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var d) ? d : 0;
        if (month == 0 || (month == 1 && day <= 1))
            return (year, int.MaxValue);

        return (year, (month * 100) + (day == 0 ? 99 : day));
    }
}
