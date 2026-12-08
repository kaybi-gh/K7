using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Enums;
using K7.Server.Infrastructure.MediaProcessing.MetadataProvider;

namespace K7.Server.Application.UnitTests.Infrastructure.MediaProcessing;

[TestFixture]
public class ExternalTitleScriptsTests
{
    private const string Japanese = "進撃の巨人";
    private const string Korean = "오징어 게임";
    private const string Russian = "Мастер";

    [TestCase(Japanese)]
    [TestCase(Korean)]
    [TestCase(Russian)]
    [TestCase("Naruto ナルト")]
    public void IsUnreadable_ShouldBeTrue_WhenALetterIsNotLatin(string title) =>
        ExternalTitleScripts.IsUnreadable(title).Should().BeTrue();

    [TestCase("Amélie")]
    [TestCase("La casa de papel")]
    [TestCase("Chừ đã")]
    [TestCase("Łódź 1899")]
    [TestCase("2001: A Space Odyssey")]
    [TestCase("1917")]
    [TestCase("")]
    [TestCase(null)]
    public void IsUnreadable_ShouldBeFalse_WhenTheTitleIsLatinOrHasNoLetter(string? title) =>
        ExternalTitleScripts.IsUnreadable(title).Should().BeFalse();

    [TestCase("fr", true)]
    [TestCase("fr-FR", true)]
    [TestCase("en", true)]
    [TestCase("de_DE", true)]
    [TestCase("ja", false)]
    [TestCase("ja-JP", false)]
    [TestCase("ru", false)]
    [TestCase("", false)]
    [TestCase(null, false)]
    public void StandsInFor_ShouldOnlyCoverLanguagesWrittenInLatin(string? language, bool expected) =>
        ExternalTitleScripts.StandsInFor(language).Should().Be(expected);

    [Test]
    public async Task WithReadableTitlesAsync_ShouldTakeTheEnglishTitle_WhenTheOneGivenCannotBeRead()
    {
        var asked = new List<string>();
        Task<IReadOnlyList<ExternalTitle>> Read(string language)
        {
            asked.Add(language);
            IReadOnlyList<ExternalTitle> titles = language == "en"
                ?
                [
                    Title(MediaType.Serie, "1", "Attack on Titan", "A wall."),
                    Title(MediaType.Movie, "2", "Amelie", "English."),
                    Title(MediaType.Serie, "3", Korean, null)
                ]
                :
                [
                    Title(MediaType.Serie, "1", Japanese, null),
                    Title(MediaType.Movie, "2", "Amélie", "En français."),
                    Title(MediaType.Serie, "3", Korean, null),
                    Title(MediaType.Movie, "1", Russian, "Un film.")
                ];
            return Task.FromResult(titles);
        }

        var titles = await TmdbExternalCatalogProvider.WithReadableTitlesAsync("fr-FR", Read);

        asked.Should().Equal("fr-FR", "en");
        titles.Select(t => t.Title).Should().Equal("Attack on Titan", "Amélie", Korean, Russian);
        titles[0].Overview.Should().Be("A wall.", "a title with no overview takes the English one with its title");
        titles[1].Overview.Should().Be("En français.");
        titles[3].Title.Should().Be(Russian, "a movie and a show can share a number: the show named 1 is not this movie");
    }

    [Test]
    public async Task WithReadableTitlesAsync_ShouldReadOnce_WhenEveryTitleCanBeRead()
    {
        var calls = 0;
        var titles = await TmdbExternalCatalogProvider.WithReadableTitlesAsync("fr", _ =>
        {
            calls++;
            return Task.FromResult<IReadOnlyList<ExternalTitle>>([Title(MediaType.Movie, "2", "Amélie", null)]);
        });

        calls.Should().Be(1);
        titles.Should().ContainSingle();
    }

    [Test]
    public async Task WithReadableTitlesAsync_ShouldReadOnce_WhenTheLanguageIsNotWrittenInLatin()
    {
        var calls = 0;
        var titles = await TmdbExternalCatalogProvider.WithReadableTitlesAsync("ja", _ =>
        {
            calls++;
            return Task.FromResult<IReadOnlyList<ExternalTitle>>([Title(MediaType.Serie, "3", Korean, null)]);
        });

        calls.Should().Be(1);
        titles.Single().Title.Should().Be(Korean);
    }

    [Test]
    public async Task WithReadableTitlesAsync_ShouldKeepTheList_WhenTheEnglishReadFails()
    {
        var titles = await TmdbExternalCatalogProvider.WithReadableTitlesAsync("fr", language => language == "en"
            ? throw new HttpRequestException("down")
            : Task.FromResult<IReadOnlyList<ExternalTitle>>([Title(MediaType.Serie, "1", Japanese, null)]));

        titles.Single().Title.Should().Be(Japanese);
    }

    [Test]
    public async Task WithReadableTitlesAsync_ShouldLetACancellationThrough()
    {
        var act = () => TmdbExternalCatalogProvider.WithReadableTitlesAsync("fr", language => language == "en"
            ? throw new OperationCanceledException()
            : Task.FromResult<IReadOnlyList<ExternalTitle>>([Title(MediaType.Serie, "1", Japanese, null)]));

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    private static ExternalTitle Title(MediaType type, string id, string title, string? overview) =>
        new(type, id, title, 2020, PosterUrl: null, BackdropUrl: null, overview, Rating: null);
}
