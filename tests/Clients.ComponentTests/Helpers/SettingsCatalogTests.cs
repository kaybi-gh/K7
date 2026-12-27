using System.Globalization;
using System.Reflection;
using K7.Clients.Shared.UI.Helpers;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Helpers;

[TestFixture]
public class SettingsCatalogTests
{
    private ServiceProvider _services = null!;
    private CultureInfo _culture = null!;

    private IStringLocalizerFactory Localizers => _services.GetRequiredService<IStringLocalizerFactory>();

    [SetUp]
    public void SetUp()
    {
        _culture = CultureInfo.CurrentUICulture;
        _services = new ServiceCollection()
            .AddLogging()
            .AddLocalization(options => options.ResourcesPath = "Resources")
            .BuildServiceProvider();
    }

    [TearDown]
    public void TearDown()
    {
        CultureInfo.CurrentUICulture = _culture;
        _services.Dispose();
    }

    [TestCase("fr")]
    [TestCase("en")]
    public void Texts_ShouldAllExist(string language)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);

        AllTexts().Where(text => Localizers.Create(text.Source)[text.Key].ResourceNotFound)
            .Select(text => text.Id)
            .Should().BeEmpty();
    }

    [Test]
    public void Pages_ShouldAllHaveARoute()
    {
        var routes = typeof(SettingsCatalog).Assembly.GetTypes()
            .SelectMany(type => type.GetCustomAttributes<RouteAttribute>())
            .Select(route => route.Template)
            .ToHashSet();

        SettingsCatalog.Pages.Select(page => page.Href)
            .Where(href => !routes.Contains(href) && !routes.Contains($"{href[..href.LastIndexOf('/')]}/{{Section}}"))
            .Should().BeEmpty();
    }

    [Test]
    public void Settings_ShouldHaveOneAddressEach() =>
        SettingsCatalog.Settings.Select(setting => setting.Href).Should().OnlyHaveUniqueItems();

    [Test]
    public void Settings_ShouldMatchTheRowsOfThePages()
    {
        var rows = SourceFiles()
            .SelectMany(file => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(file), "(?:<K7SettingRow SettingId=|SettingIds\\.Anchor\\()\"([A-Za-z]+\\.[A-Za-z]+)\"").Select(match => match.Groups[1].Value))
            .ToHashSet();
        var listed = SettingsCatalog.Settings
            .Where(setting => setting.Id == setting.Label.Id)
            .Select(setting => setting.Id)
            .ToHashSet();

        rows.Should().BeEquivalentTo(listed);
    }

    [Test]
    public void AdvancedSettings_ShouldAllBeListed()
    {
        var listed = SettingsCatalog.Settings.Select(setting => setting.Id).ToHashSet();

        typeof(AdvancedSettings).GetProperties()
            .SelectMany(property => (IReadOnlyList<string>)property.GetValue(null)!)
            .Where(id => !listed.Contains(id))
            .Should().BeEmpty();
    }

    [TestCase("fr")]
    [TestCase("en")]
    public void Keywords_ShouldAllNameAPageOrASetting(string language)
    {
        var ids = AllTexts().Select(text => text.Id).ToHashSet();
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);

        Localizers.Create(typeof(SettingsKeywords)).GetAllStrings(includeParentCultures: true)
            .Select(keyword => keyword.Name)
            .Should().NotBeEmpty().And.BeSubsetOf(ids);
    }

    [TestCase("theme musical", "/settings/video-playback/theme-songs")]
    [TestCase("sous titres", "/settings/video-playback/subtitles")]
    [TestCase("SOUS-TITRES", "/settings/video-playback/subtitles")]
    [TestCase("mot passe", "/settings/account/authentication#setting-SettingsAccountPage.Password")]
    [TestCase("trakt", "/settings/scrobbling")]
    [TestCase("syncplay", "/settings/syncplay")]
    [TestCase("interface", "/settings/interface/appearance")]
    [TestCase("masquer", "/settings/content/libraries")]
    [TestCase("replaygain", "/settings/audio-player/sound#setting-audio-player.loudnessEnabled")]
    [TestCase("bande annonce", "/settings/video-playback/controls#setting-video-player.openTrailersExternally")]
    public void Find_ShouldReachTheSetting_WhateverTheWording(string query, string expected)
    {
        Search(new SettingsSearchAudience()).Find(query).Select(result => result.Href).Should().Contain(expected);
    }

    [Test]
    public void Find_ShouldPutTheNameBeforeTheKeywords()
    {
        Search(new SettingsSearchAudience()).Find("egaliseur")[0].Href.Should().StartWith("/settings/audio-player/sound#");
    }

    [Test]
    public void Find_ShouldNotShowTheServer_WhenTheAccountIsNotAnAdministrator()
    {
        Search(new SettingsSearchAudience()).Find("transcodage").Should().BeEmpty();
        Search(new SettingsSearchAudience(IsAdmin: true)).Find("transcodage")[0].Href.Should().Be("/admin/transcoding");
    }

    [Test]
    public void Find_ShouldPutTheServerFirst_WhenOpenedFromTheAdministration()
    {
        Search(new SettingsSearchAudience(IsAdmin: true)).Find("egaliseur")[0].IsServer.Should().BeFalse();
        Search(new SettingsSearchAudience(IsAdmin: true, ServerFirst: true)).Find("egaliseur")[0].IsServer.Should().BeTrue();
    }

    [Test]
    public void Find_ShouldOnlyShowWhatAGuestCanOpen()
    {
        var search = Search(new SettingsSearchAudience(IsGuest: true));

        search.Find("mot de passe").Should().BeEmpty();
        search.Find("apparence").Should().NotBeEmpty();
    }

    [Test]
    public void Find_ShouldOnlyShowDownloadsInTheApplications()
    {
        Search(new SettingsSearchAudience()).Find("hors ligne").Should().BeEmpty();
        Search(new SettingsSearchAudience(IsNative: true)).Find("hors ligne").Should().NotBeEmpty();
    }

    [TestCase("")]
    [TestCase("  ")]
    [TestCase("zzzz")]
    public void Find_ShouldBeEmpty_WhenNothingMatches(string query) =>
        Search(new SettingsSearchAudience(IsAdmin: true)).Find(query).Should().BeEmpty();

    private SettingsSearch Search(SettingsSearchAudience audience)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fr");
        return new SettingsSearch(Localizers, audience);
    }

    private static IEnumerable<SettingsCatalogText> AllTexts() =>
        SettingsCatalog.Pages.SelectMany(page => new[] { page.Title, page.Parent }).OfType<SettingsCatalogText>()
            .Concat(SettingsCatalog.Settings.Select(setting => setting.Label))
            .Distinct();

    private static IEnumerable<string> SourceFiles()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "src", "Clients")))
            directory = directory.Parent;

        var root = Path.Combine(directory!.FullName, "src", "Clients", "Shared", "UI");
        return new[] { "Components", "Pages" }
            .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), "*.razor", SearchOption.AllDirectories));
    }
}
