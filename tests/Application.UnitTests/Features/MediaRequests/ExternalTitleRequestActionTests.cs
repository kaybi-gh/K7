using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.UnitTests.Features.MediaRequests;

/// <summary>What the menu of a card offers about a request, decided from what the list already read.</summary>
[TestFixture]
public class ExternalTitleRequestActionTests
{
    private DiscoveryTestBed _bed = null!;
    private ExternalTitleStateResolver _resolver = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new DiscoveryTestBed();
        _resolver = new ExternalTitleStateResolver(
            _bed.Context,
            new MediaAccessFilter(_bed.Context),
            _bed.Library,
            new MediaRequestOfferReader(_bed.Access, _bed.Policy, _bed.Quota));
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private async Task<ExternalTitleDto> ReadAsync(MediaType mediaType, string externalId, bool requestOffers = true)
    {
        var title = new ExternalTitle(mediaType, externalId, "Title", 2024, null, null, null, null);
        var dtos = await _resolver.ToDtosAsync("tmdb", [title], _bed.UserId, null, requestOffers: requestOffers);
        return dtos.Single();
    }

    [Test]
    public async Task Action_ShouldBeRequest_WhenNobodyAsked()
    {
        var dto = await ReadAsync(MediaType.Movie, "10");

        dto.RequestAction.Should().Be(ExternalTitleRequestAction.Request);
        dto.JoinableRequestId.Should().BeNull();
    }

    [Test]
    public async Task Action_ShouldBeNone_WhenTheListOffersNoRequest()
    {
        var dto = await ReadAsync(MediaType.Movie, "10", requestOffers: false);

        dto.RequestAction.Should().Be(ExternalTitleRequestAction.None);
    }

    [Test]
    public async Task Action_ShouldBeNone_WhenRequestsAreOff()
    {
        _bed.Settings = _bed.Settings with { RequestsEnabled = false };

        (await ReadAsync(MediaType.Movie, "10")).RequestAction.Should().Be(ExternalTitleRequestAction.None);
    }

    [Test]
    public async Task Action_ShouldBeNone_WhenDiscoverIsOff()
    {
        _bed.Settings = _bed.Settings with { DiscoverEnabled = false };

        (await ReadAsync(MediaType.Movie, "10")).RequestAction.Should().Be(ExternalTitleRequestAction.None);
    }

    [Test]
    public async Task Action_ShouldBeNone_WithoutTheRight()
    {
        _bed.Settings = _bed.Settings with { DefaultRequestRights = new MediaRequestRightsDto { Movies = [] } };

        (await ReadAsync(MediaType.Movie, "10")).RequestAction.Should().Be(ExternalTitleRequestAction.None);
    }

    [Test]
    public async Task Action_ShouldBeState_WhenTheServerHasTheTitle()
    {
        _bed.AddCatalogMovie("Dune", "10");
        await _bed.SaveAsync();

        (await ReadAsync(MediaType.Movie, "10")).RequestAction.Should().Be(ExternalTitleRequestAction.State);
    }

    [Test]
    public async Task Action_ShouldBeQuotaReached_WhenTheQuotaIsUsedUp()
    {
        _bed.Settings = _bed.Settings with { MovieQuotaLimit = 1 };
        _bed.AddRequest(MediaType.Movie, "20");
        await _bed.SaveAsync();

        (await ReadAsync(MediaType.Movie, "10")).RequestAction.Should().Be(ExternalTitleRequestAction.QuotaReached);
    }

    [Test]
    public async Task Action_ShouldBeJoin_OnAPendingRequestOfSomeoneElse()
    {
        var request = _bed.AddRequest(MediaType.Movie, "10", userId: _bed.Catalog.AddOtherUser());
        await _bed.SaveAsync();

        var dto = await ReadAsync(MediaType.Movie, "10");

        dto.RequestAction.Should().Be(ExternalTitleRequestAction.Join);
        dto.JoinableRequestId.Should().Be(request.Id);
        dto.RequestedByYou.Should().BeFalse();
    }

    [Test]
    public async Task Action_ShouldBeState_OnARequestTheAccountAlreadyJoined()
    {
        var request = _bed.AddRequest(MediaType.Movie, "10", userId: _bed.Catalog.AddOtherUser());
        request.AddRequester(_bed.UserId, _bed.Time.GetUtcNow());
        await _bed.SaveAsync();

        var dto = await ReadAsync(MediaType.Movie, "10");

        dto.RequestAction.Should().Be(ExternalTitleRequestAction.State);
        dto.RequestedByYou.Should().BeTrue();
    }

    [TestCase(MediaRequestStatus.Approved)]
    [TestCase(MediaRequestStatus.Failed)]
    public async Task Action_ShouldBeState_OnARequestAlreadyAccepted(MediaRequestStatus status)
    {
        _bed.AddRequest(MediaType.Movie, "10", status, _bed.Catalog.AddOtherUser());
        await _bed.SaveAsync();

        (await ReadAsync(MediaType.Movie, "10")).RequestAction.Should().Be(ExternalTitleRequestAction.State);
    }

    [Test]
    public async Task Action_ShouldBeQuotaReached_OnAPendingRequestOfSomeoneElse_WhenTheQuotaIsUsedUp()
    {
        _bed.Settings = _bed.Settings with { MovieQuotaLimit = 1 };
        _bed.AddRequest(MediaType.Movie, "20");
        _bed.AddRequest(MediaType.Movie, "10", userId: _bed.Catalog.AddOtherUser());
        await _bed.SaveAsync();

        var dto = await ReadAsync(MediaType.Movie, "10");

        dto.RequestAction.Should().Be(ExternalTitleRequestAction.QuotaReached);
        dto.JoinableRequestId.Should().BeNull();
    }

    [Test]
    public async Task Action_ShouldNameNoRequest_WhenASeriesHasSeveralToJoin()
    {
        var other = _bed.Catalog.AddOtherUser();
        _bed.AddRequest(MediaType.Serie, "30", userId: other).Seasons = "1";
        _bed.AddRequest(MediaType.Serie, "30", userId: other).Seasons = "2";
        await _bed.SaveAsync();

        var dto = await ReadAsync(MediaType.Serie, "30");

        dto.RequestAction.Should().Be(ExternalTitleRequestAction.Join);
        dto.JoinableRequestId.Should().BeNull("the seasons are picked on the page of the series");
    }
}
