using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Features.Restrictions.Services;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.UnitTests.Features.Discovery;

[TestFixture]
public class ExternalCatalogServiceTests
{
    private static readonly DateOnly _today = new(2026, 6, 1);

    private DiscoveryTestBed _bed = null!;

    [SetUp]
    public void SetUp() => _bed = new DiscoveryTestBed();

    [TearDown]
    public void TearDown() => _bed.Dispose();

    // Born 2014-01-01: 12 years old on the test date.
    private static AgeRestrictionGate Gate(bool hideUnrated = true) => new(new DateOnly(2014, 1, 1), hideUnrated);

    [TestCase("PG", true)]
    [TestCase("12", true)]
    [TestCase("PG-13", false)]
    [TestCase("R", false)]
    [TestCase("16", false)]
    public void IsAllowed_ShouldCompareTheCertificationWithTheAgeOfTheViewer(string contentRating, bool expected)
    {
        ExternalCatalogService.IsAllowed(contentRating, Gate(), _today).Should().Be(expected);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("Unknown scale")]
    public void IsAllowed_ShouldHideATitleWithoutReadableCertification_WhenUnratedTitlesAreHidden(string? contentRating)
    {
        ExternalCatalogService.IsAllowed(contentRating, Gate(hideUnrated: true), _today).Should().BeFalse();
        ExternalCatalogService.IsAllowed(contentRating, Gate(hideUnrated: false), _today).Should().BeTrue();
    }

    [Test]
    public void IsAllowed_ShouldRefuseAnAdultTitle_EvenWithoutAgeRestriction()
    {
        var details = new ExternalTitleDetails(
            new ExternalTitle(MediaType.Movie, "1", "Adult", null, null, null, null, null, Adult: true), [], null, null, null, null, null);

        _bed.ExternalCatalog.IsAllowed(details, ageGate: null).Should().BeFalse();
    }

    [Test]
    public async Task GetDetailsAsync_ShouldAskTheProviderOnce_WhenTheTitleIsReadTwice()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");

        var first = await _bed.ExternalCatalog.GetDetailsAsync(MediaType.Movie, "10");
        var second = await _bed.ExternalCatalog.GetDetailsAsync(MediaType.Movie, "10");

        first!.Title.Title.Should().Be("Dune");
        second.Should().BeSameAs(first);
        await _bed.Provider.Received(1).GetDetailsAsync(MediaType.Movie, "10", "fr", Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task GetDetailsAsync_ShouldReturnNull_WhenTheProviderFails()
    {
        _bed.Provider.GetDetailsAsync(MediaType.Movie, "10", Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns<Task<ExternalTitleDetails?>>(_ => throw new HttpRequestException("down"));

        var details = await _bed.ExternalCatalog.GetDetailsAsync(MediaType.Movie, "10");

        details.Should().BeNull();
    }

    [Test]
    public async Task GetTrendingAsync_ShouldReturnAnEmptyList_WhenTheProviderFails()
    {
        _bed.Provider.GetTrendingAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns<Task<IReadOnlyList<ExternalTitle>>>(_ => throw new HttpRequestException("down"));

        var titles = await _bed.ExternalCatalog.GetTrendingAsync(MediaType.Movie);

        titles.Should().BeEmpty();
    }

    [Test]
    public async Task FilterAsync_ShouldOnlyDropAdultTitles_WhenThereIsNoAgeRestriction()
    {
        var family = _bed.AddTitle(MediaType.Movie, "1", "Family");
        var adult = _bed.AddTitle(MediaType.Movie, "2", "Adult", adult: true);

        var allowed = await _bed.ExternalCatalog.FilterAsync([family, adult], ageGate: null, limit: 10);

        allowed.Should().ContainSingle().Which.ExternalId.Should().Be("1");
        await _bed.Provider.DidNotReceive().GetDetailsAsync(Arg.Any<MediaType>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task FilterAsync_ShouldReadEachCertification_WhenTheViewerHasAnAgeRestriction()
    {
        var kids = _bed.AddTitle(MediaType.Movie, "1", "Kids", contentRating: "PG");
        var horror = _bed.AddTitle(MediaType.Movie, "2", "Horror", contentRating: "R");
        var unrated = _bed.AddTitle(MediaType.Serie, "3", "Unrated");
        var teen = _bed.AddTitle(MediaType.Serie, "4", "Teen", contentRating: "12");

        var allowed = await _bed.ExternalCatalog.FilterAsync([kids, horror, unrated, teen], Gate(), limit: 10);

        allowed.Select(t => t.ExternalId).Should().Equal("1", "4");
    }

    [Test]
    public async Task FilterAsync_ShouldStopAtTheLimit()
    {
        var titles = Enumerable.Range(1, 12)
            .Select(i => _bed.AddTitle(MediaType.Movie, i.ToString(), $"Movie {i}", contentRating: "PG"))
            .ToList();

        var allowed = await _bed.ExternalCatalog.FilterAsync(titles, Gate(), limit: 3);

        allowed.Select(t => t.ExternalId).Should().Equal("1", "2", "3");
    }
}
