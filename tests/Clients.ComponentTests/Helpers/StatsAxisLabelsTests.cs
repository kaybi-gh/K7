using System.Globalization;
using K7.Clients.Shared.UI.Helpers;

namespace K7.Clients.ComponentTests.Helpers;

[TestFixture]
public class StatsAxisLabelsTests
{
    [TestCase("fr-FR", 0, "dim.")]
    [TestCase("en-US", 0, "Sun")]
    [TestCase("en-US", 6, "Sat")]
    public void Weekday_ShouldUseTheLanguageOfTheApp_WhenDayIsGiven(string culture, int day, string expected)
    {
        using var _ = new CultureScope(culture);

        StatsAxisLabels.Weekday(day).Should().Be(expected);
    }

    [TestCase("fr-FR", "5 mars")]
    [TestCase("en-US", "Mar 5")]
    public void Day_ShouldFollowTheOrderOfTheLanguage_WhenDateIsGiven(string culture, string expected)
    {
        using var _ = new CultureScope(culture);

        StatsAxisLabels.Day(new DateOnly(2026, 3, 5)).Should().Be(expected);
    }

    private sealed class CultureScope : IDisposable
    {
        private readonly CultureInfo _previous = CultureInfo.CurrentCulture;

        public CultureScope(string name) => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);

        public void Dispose() => CultureInfo.CurrentCulture = _previous;
    }
}
