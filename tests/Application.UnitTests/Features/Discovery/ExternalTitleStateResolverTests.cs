using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.UnitTests.Features.Discovery;

/// <summary>Whether the server has a title of the provider, for the cards of Discover.</summary>
[TestFixture]
public class ExternalTitleStateResolverTests
{
    private const string Show = "456";

    private DiscoveryTestBed _bed = null!;

    [SetUp]
    public void SetUp() => _bed = new DiscoveryTestBed();

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private Task<ExternalTitleStates> ResolveAsync(MediaType mediaType, string externalId) =>
        _bed.States.ResolveAsync("tmdb", [new ExternalTitleKey(mediaType, externalId)], _bed.UserId, null);

    [Test]
    public async Task Resolve_ShouldFindTheSeries_WhenTheServerHasOnlyItsLastSeasons()
    {
        var (serieId, _) = _bed.AddCatalogSerie("The Simpsons", Show, (34, 22), (35, 18), (36, 18), (37, 4));
        await _bed.SaveAsync();

        var states = await ResolveAsync(MediaType.Serie, Show);

        states.IsInCatalog(new ExternalTitleKey(MediaType.Serie, Show)).Should().BeTrue();
        states.GetAccessibleMediaId(new ExternalTitleKey(MediaType.Serie, Show)).Should().Be(serieId);
    }

    [Test]
    public async Task ToDtos_ShouldKeepTheSeriesOnTheServer_WhenItsMissingSeasonsAreRequested()
    {
        var (serieId, _) = _bed.AddCatalogSerie("The Simpsons", Show, (34, 22), (35, 18));
        var request = _bed.AddRequest(MediaType.Serie, Show);
        request.Seasons = "1,2,3";
        await _bed.SaveAsync();
        var title = _bed.AddSerieTitle(Show, "The Simpsons", "71663", (1, 13, null), (34, 22, null), (35, 18, null));

        var dto = (await _bed.States.ToDtosAsync("tmdb", [title], _bed.UserId, null)).Single();

        // The card reads both: the series is on the server, the request is for what it lacks.
        dto.CatalogMediaId.Should().Be(serieId);
        dto.RequestStatus.Should().Be(MediaRequestStatus.Pending);
    }
}
