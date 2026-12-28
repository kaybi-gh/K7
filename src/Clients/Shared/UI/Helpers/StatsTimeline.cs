using System.Globalization;
using K7.Shared.Dtos;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>
/// Spreads the days played over a whole period, empty ones included: by day up to two months, by
/// month up to three years, by year beyond.
/// </summary>
public static class StatsTimeline
{
    private const int MaxDays = 62;
    private const int MaxMonths = 36;

    public enum Step
    {
        Day,
        Month,
        Year
    }

    public sealed record Bucket(DateOnly Start, Step Step, double Minutes, int Plays)
    {
        /// <summary>Short, for the axis.</summary>
        public string Label(bool severalYears) => Step switch
        {
            Step.Day => StatsAxisLabels.Day(Start),
            Step.Month => Start.ToString(severalYears ? "MMM yy" : "MMM", CultureInfo.CurrentCulture),
            _ => Start.ToString("yyyy", CultureInfo.CurrentCulture)
        };

        /// <summary>In full, for a tooltip.</summary>
        public string FullLabel => Step switch
        {
            Step.Day => Start.ToString("D", CultureInfo.CurrentCulture),
            Step.Month => Start.ToString("Y", CultureInfo.CurrentCulture),
            _ => Start.ToString("yyyy", CultureInfo.CurrentCulture)
        };
    }

    public static IReadOnlyList<Bucket> Build(
        IReadOnlyList<TimeSeriesPointDto> points,
        string period,
        DateOnly today,
        DateOnly? from = null,
        DateOnly? to = null)
    {
        var days = points.Select(p => DateOnly.FromDateTime(p.Date)).ToList();
        var start = period switch
        {
            "week" => today.AddDays(-7),
            "month" => today.AddMonths(-1),
            "year" => today.AddYears(-1),
            "custom" when from is { } first => first,
            _ => days.Count > 0 ? days.Min() : today
        };
        var end = period == "custom" && to is { } last ? last : today;

        // A play just outside the bounds (clock of the device, time zone) still counts.
        if (days.Count > 0)
        {
            start = days.Min() < start ? days.Min() : start;
            end = days.Max() > end ? days.Max() : end;
        }

        if (end < start)
            return [];

        var step = end.DayNumber - start.DayNumber <= MaxDays ? Step.Day
            : ((end.Year - start.Year) * 12) + end.Month - start.Month <= MaxMonths ? Step.Month
            : Step.Year;

        var played = points
            .GroupBy(p => Floor(DateOnly.FromDateTime(p.Date), step))
            .ToDictionary(g => g.Key, g => (Minutes: g.Sum(p => p.WatchTimeMinutes), Plays: g.Sum(p => p.Count)));

        var buckets = new List<Bucket>();
        for (var day = Floor(start, step); day <= end; day = Next(day, step))
        {
            var (minutes, plays) = played.GetValueOrDefault(day);
            buckets.Add(new Bucket(day, step, minutes, plays));
        }

        return buckets;
    }

    private static DateOnly Floor(DateOnly day, Step step) => step switch
    {
        Step.Month => new DateOnly(day.Year, day.Month, 1),
        Step.Year => new DateOnly(day.Year, 1, 1),
        _ => day
    };

    private static DateOnly Next(DateOnly day, Step step) => step switch
    {
        Step.Month => day.AddMonths(1),
        Step.Year => day.AddYears(1),
        _ => day.AddDays(1)
    };
}
