using System.Globalization;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>Short labels for the axes of the statistics, in the language of the app.</summary>
public static class StatsAxisLabels
{
    /// <summary>Day and short month in the order of the language: "12 mars", "Mar 12".</summary>
    public static string Day(DateOnly date)
    {
        var culture = CultureInfo.CurrentCulture;
        return date.ToString(culture.DateTimeFormat.MonthDayPattern.Replace("MMMM", "MMM"), culture);
    }

    /// <summary>Short name of a weekday, 0 being Sunday.</summary>
    public static string Weekday(int day) =>
        CultureInfo.CurrentCulture.DateTimeFormat.GetAbbreviatedDayName((DayOfWeek)(day % 7));
}
