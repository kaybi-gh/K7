using System.Globalization;
using System.Resources;
using K7.Clients.Shared.UI.Pages.MySpace;

namespace K7.Clients.ComponentTests.Pages;

/// <summary>
/// Inside My Space the possessive is redundant: its entries and the pages they open are named
/// "Collections", not "My collections". My Space itself keeps it.
/// </summary>
[TestFixture]
public class MySpaceTextsTests
{
    private static readonly string[] _possessives = ["mes ", "mon ", "ma ", "my "];

    private static string Read(Type page, string key, string culture)
    {
        var name = page.Assembly.GetManifestResourceNames()
            .Single(n => n.EndsWith($".Pages.MySpace.{page.Name}.resources", StringComparison.Ordinal));
        var manager = new ResourceManager(name[..^".resources".Length], page.Assembly);
        return manager.GetString(key, CultureInfo.GetCultureInfo(culture)) ?? throw new AssertionException($"{key} is missing");
    }

    [TestCase(typeof(MySpacePage), "Playlists")]
    [TestCase(typeof(MySpacePage), "Collections")]
    [TestCase(typeof(MySpacePage), "Stats")]
    [TestCase(typeof(MySpacePage), "History")]
    [TestCase(typeof(MySpacePage), "Downloads")]
    [TestCase(typeof(MySpacePage), "Reviews")]
    [TestCase(typeof(MySpacePage), "Shares")]
    [TestCase(typeof(MySpacePlaylistsPage), "PageTitle")]
    [TestCase(typeof(MySpaceCollectionsPage), "PageTitle")]
    [TestCase(typeof(MySpaceStatsPage), "PageTitle")]
    [TestCase(typeof(MySpaceDownloadsPage), "PageTitle")]
    [TestCase(typeof(MySpaceReviewsPage), "PageTitle")]
    [TestCase(typeof(MySpaceSharesPage), "Title")]
    public void Entry_ShouldNotRepeatThePossessive_WhenItIsInsideMySpace(Type page, string key)
    {
        foreach (var culture in new[] { "fr", "en" })
        {
            var text = Read(page, key, culture);

            _possessives.Should().NotContain(
                word => text.StartsWith(word, StringComparison.OrdinalIgnoreCase),
                $"\"{text}\" ({culture}) is already inside My Space");
        }
    }

    [TestCase(typeof(MySpacePage), "Downloads", "fr", "T\u00e9l\u00e9chargements")]
    [TestCase(typeof(MySpaceDownloadsPage), "PageTitle", "fr", "T\u00e9l\u00e9chargements")]
    [TestCase(typeof(MySpacePage), "Downloads", "en", "Downloads")]
    [TestCase(typeof(MySpacePage), "PageTitle", "fr", "Mon espace")]
    [TestCase(typeof(MySpacePage), "PageTitle", "en", "My Space")]
    public void Entry_ShouldReadAsExpected_WhenItNamesAPlace(Type page, string key, string culture, string expected) =>
        Read(page, key, culture).Should().Be(expected);
}
