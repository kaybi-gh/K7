using Ardalis.GuardClauses;
using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Queries.GetExternalTitle;
using K7.Server.Application.Features.Discovery.Queries.SearchExternalTitles;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Metadatas;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.UnitTests.Features.Discovery;

[TestFixture]
public class GetExternalTitleQueryHandlerTests
{
    private DiscoveryTestBed _bed = null!;
    private GetExternalTitleQueryHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new DiscoveryTestBed();
        _handler = new GetExternalTitleQueryHandler(
            _bed.Context, _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.Music, _bed.States, _bed.Quota, _bed.Policy, _bed.SerieOptions, _bed.Progress, _bed.Destinations, _bed.Names);
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public async Task Handle_ShouldDescribeATitleTheServerDoesNotHave()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune", contentRating: "PG-13");

        var title = await _handler.Handle(new GetExternalTitleQuery(MediaType.Movie, "10"), CancellationToken.None);

        title.Title.Should().Be("Dune");
        title.ContentRating.Should().Be("PG-13");
        title.Genres.Should().Equal("Drama");
        title.CatalogMediaId.Should().BeNull();
        title.InWishes.Should().BeFalse();
        title.Request.Should().BeNull();
        title.CanRequest.Should().BeTrue();
        title.QuotaRemaining.Should().BeNull();
    }

    [Test]
    public async Task Handle_ShouldGiveTheTrailersOfTheProvider()
    {
        var summary = _bed.AddTitle(MediaType.Movie, "10", "Dune");
        var details = new ExternalTitleDetails(
            summary,
            ["Drama"],
            ContentRating: null,
            RuntimeMinutes: 155,
            Tagline: null,
            TvdbId: null,
            ImdbId: null,
            Trailers: [new TrailerInfo { Key = "n9xhJrPXop4", Name = "Official Trailer", Site = "YouTube", Type = "Trailer", Language = "en" }]);
        _bed.Provider.GetDetailsAsync(MediaType.Movie, "10", Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(details);

        var title = await _handler.Handle(new GetExternalTitleQuery(MediaType.Movie, "10"), CancellationToken.None);

        title.Trailers.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new { Key = "n9xhJrPXop4", Name = "Official Trailer", Site = "YouTube", Type = "Trailer", Language = "en" });
    }

    [Test]
    public async Task Handle_ShouldGiveNoTrailer_WhenTheProviderHasNone()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");

        var title = await _handler.Handle(new GetExternalTitleQuery(MediaType.Movie, "10"), CancellationToken.None);

        title.Trailers.Should().BeEmpty();
    }

    [Test]
    public async Task Handle_ShouldCreditThoseWhoMadeTheTitle_AndPointToTheOnesTheServerHas()
    {
        var summary = _bed.AddTitle(MediaType.Movie, "10", "Dune");
        var details = new ExternalTitleDetails(
            summary,
            ["Drama"],
            ContentRating: null,
            RuntimeMinutes: 155,
            Tagline: null,
            TvdbId: null,
            ImdbId: null,
            Credits:
            [
                new ExternalCredit("137427", "Denis Villeneuve", null, ExternalCreditJobs.Director, "https://img/denis.jpg"),
                new ExternalCredit("1190668", "Timothee Chalamet", "Paul Atreides", null, null)
            ]);
        _bed.Provider.GetDetailsAsync(MediaType.Movie, "10", Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(details);
        var catalogPersonId = _bed.Catalog.AddPerson("Timothee Chalamet");
        _bed.Context.ExternalIds.Add(new ExternalId { Id = Guid.NewGuid(), PersonId = catalogPersonId, ProviderName = "tmdb", Value = "1190668" });

        // A movie of the catalog with the number of the director is not the director.
        _bed.AddCatalogMovie("Some movie", "137427");
        await _bed.SaveAsync();

        var title = await _handler.Handle(new GetExternalTitleQuery(MediaType.Movie, "10"), CancellationToken.None);

        title.Credits.Should().BeEquivalentTo(
            new[]
            {
                new ExternalCreditDto
                {
                    PersonExternalId = "137427",
                    Name = "Denis Villeneuve",
                    Job = ExternalCreditJobs.Director,
                    PictureUrl = "https://img/denis.jpg"
                },
                new ExternalCreditDto
                {
                    PersonExternalId = "1190668",
                    Name = "Timothee Chalamet",
                    Character = "Paul Atreides",
                    CatalogPersonId = catalogPersonId
                }
            },
            options => options.WithStrictOrdering());
    }

    [Test]
    public async Task Handle_ShouldCreditNobody_WhenTheProviderGivesNoCredits()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");

        var title = await _handler.Handle(new GetExternalTitleQuery(MediaType.Movie, "10"), CancellationToken.None);

        title.Credits.Should().BeEmpty();
    }

    [Test]
    public async Task Handle_ShouldPointToTheCatalog_WhenTheServerHasTheTitle()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        var mediaId = _bed.AddCatalogMovie("Dune", "10");
        await _bed.SaveAsync();

        var title = await _handler.Handle(new GetExternalTitleQuery(MediaType.Movie, "10"), CancellationToken.None);

        title.CatalogMediaId.Should().Be(mediaId);
        title.CanRequest.Should().BeFalse();
    }

    [Test]
    public async Task Handle_ShouldNotMatchAShow_WhenTheCatalogHasAMovieWithTheSameNumber()
    {
        _bed.AddTitle(MediaType.Serie, "10", "Dune: Prophecy");
        _bed.AddCatalogMovie("Dune", "10");
        await _bed.SaveAsync();

        var title = await _handler.Handle(new GetExternalTitleQuery(MediaType.Serie, "10"), CancellationToken.None);

        title.CatalogMediaId.Should().BeNull();
        title.CanRequest.Should().BeTrue();
    }

    [Test]
    public async Task Handle_ShouldSayWhoAskedAndHowFarTheRequestIs_ToAnAdministrator()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        var otherUser = _bed.Catalog.AddOtherUser();
        var request = _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Approved, otherUser);
        request.FulfillerName = "radarr";
        request.FulfillerReference = "42";
        await _bed.SaveAsync();

        var fulfiller = Substitute.For<IMediaRequestFulfiller>();
        fulfiller.Name.Returns("radarr");
        fulfiller.GetProgressAsync("42", Arg.Any<CancellationToken>())
            .Returns(new FulfillmentProgress(MediaRequestProgressStates.Downloading, 37.5, null));
        _bed.Fulfillers.Add(fulfiller);
        _bed.SetRole(Roles.Administrator);

        var title = await _handler.Handle(new GetExternalTitleQuery(MediaType.Movie, "10"), CancellationToken.None);

        title.RequestStatus.Should().Be(MediaRequestStatus.Approved);
        title.Request!.RequestedByUserId.Should().Be(otherUser);
        title.Request.RequestedByName.Should().Be($"user-{otherUser}");
        title.Request.IsOwn.Should().BeFalse();
        title.Request.Progress!.State.Should().Be(MediaRequestProgressStates.Downloading);
        title.Request.Progress.Percent.Should().Be(37.5);
        title.CanRequest.Should().BeFalse("one title has one request at a time");
    }

    [Test]
    public async Task Handle_ShouldNotSayWhoAsked_ToAnotherMember()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        var otherUser = _bed.Catalog.AddOtherUser();
        _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Pending, otherUser);
        await _bed.SaveAsync();

        var title = await _handler.Handle(new GetExternalTitleQuery(MediaType.Movie, "10"), CancellationToken.None);

        title.Request!.Status.Should().Be(MediaRequestStatus.Pending);
        title.Request.RequestedByUserId.Should().Be(Guid.Empty);
        title.Request.RequestedByName.Should().BeNull();
        title.Request.IsOwn.Should().BeFalse();
    }

    [Test]
    public async Task Handle_ShouldSayTheRequestIsTheirs_ToItsAuthor()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Pending);
        await _bed.SaveAsync();

        var title = await _handler.Handle(new GetExternalTitleQuery(MediaType.Movie, "10"), CancellationToken.None);

        title.Request!.IsOwn.Should().BeTrue();
        title.Request.RequestedByUserId.Should().Be(_bed.UserId);
    }

    [Test]
    public async Task Handle_ShouldReadARequestAsAvailable_WhenItsTitleReachedTheCatalog()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Approved);
        _bed.AddCatalogMovie("Dune", "10");
        await _bed.SaveAsync();

        var title = await _handler.Handle(new GetExternalTitleQuery(MediaType.Movie, "10"), CancellationToken.None);

        title.RequestStatus.Should().Be(MediaRequestStatus.Available);
        title.Request!.Status.Should().Be(MediaRequestStatus.Available);
        title.Request.Progress.Should().BeNull();
    }

    [Test]
    public async Task Handle_ShouldLetATitleBeAskedAgain_WhenItsRequestWasRefused()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Declined);
        await _bed.SaveAsync();

        var title = await _handler.Handle(new GetExternalTitleQuery(MediaType.Movie, "10"), CancellationToken.None);

        title.Request.Should().BeNull();
        title.CanRequest.Should().BeTrue();
    }

    [Test]
    public async Task Handle_ShouldReportTheQuotaLeft()
    {
        _bed.Settings = _bed.Settings with { MovieQuotaLimit = 2, MovieQuotaDays = 7 };
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        _bed.AddRequest(MediaType.Movie, "20");
        _bed.AddRequest(MediaType.Movie, "21");
        await _bed.SaveAsync();

        var title = await _handler.Handle(new GetExternalTitleQuery(MediaType.Movie, "10"), CancellationToken.None);

        title.QuotaRemaining.Should().Be(0);
        title.CanRequest.Should().BeFalse();
    }

    [Test]
    public async Task Handle_ShouldRefuse_WhenTheTitleIsAboveTheAgeOfTheViewer()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Horror", contentRating: "R");
        var user = await _bed.Context.Users.FindAsync(_bed.UserId);
        user!.AgeRestrictionEnabled = true;
        user.DateOfBirth = new DateOnly(2014, 1, 1);
        await _bed.SaveAsync();

        var act = () => _handler.Handle(new GetExternalTitleQuery(MediaType.Movie, "10"), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }

    [Test]
    public async Task Handle_ShouldRefuse_WhenTheAccountMayNotBrowse()
    {
        // A guest keeps no collection: titles outside the catalog stay closed to it.
        _bed.SetRole(Roles.Guest);
        _bed.AddTitle(MediaType.Movie, "10", "Dune");

        var act = () => _handler.Handle(new GetExternalTitleQuery(MediaType.Movie, "10"), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }

    [Test]
    public async Task Handle_ShouldRefuse_WhenDiscoverIsOff_EvenForATitleInTheWishes()
    {
        _bed.Settings = new DiscoverySettingsDto { DiscoverEnabled = false, RequestsEnabled = true };
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        _bed.AddWish(MediaType.Movie, "10");
        await _bed.SaveAsync();

        var act = () => _handler.Handle(new GetExternalTitleQuery(MediaType.Movie, "10"), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }

    [Test]
    public async Task Handle_ShouldRefuse_WhenTheKindOfTheTitleIsOff()
    {
        _bed.Settings = _bed.Settings with { SerieDiscoverEnabled = false };
        _bed.AddTitle(MediaType.Serie, "12", "Severance");
        _bed.AddTitle(MediaType.Movie, "10", "Dune");

        var serie = () => _handler.Handle(new GetExternalTitleQuery(MediaType.Serie, "12"), CancellationToken.None);
        var movie = await _handler.Handle(new GetExternalTitleQuery(MediaType.Movie, "10"), CancellationToken.None);

        await serie.Should().ThrowAsync<ForbiddenAccessException>();
        movie.Title.Should().Be("Dune");
    }

    [Test]
    public async Task Handle_ShouldThrowNotFound_WhenTheProviderDoesNotKnowTheTitle()
    {
        var act = () => _handler.Handle(new GetExternalTitleQuery(MediaType.Movie, "404"), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Test]
    public async Task Handle_ShouldThrowNotFound_WhenTheKindIsNotAMovieOrASeries()
    {
        var act = () => _handler.Handle(new GetExternalTitleQuery(MediaType.MusicAlbum, "10"), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Test]
    public async Task Search_ShouldFlagWhatTheUserKeptAndWhatTheServerHas()
    {
        var dune = _bed.AddTitle(MediaType.Movie, "10", "Dune");
        var arrival = _bed.AddTitle(MediaType.Movie, "11", "Arrival");
        _bed.Provider.SearchAsync("villeneuve", Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns([dune, arrival]);
        var mediaId = _bed.AddCatalogMovie("Dune", "10");
        _bed.AddWish(MediaType.Movie, "11");
        await _bed.SaveAsync();
        var handler = new SearchExternalTitlesQueryHandler(_bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.Music, _bed.Identifiers, _bed.States);

        var results = await handler.Handle(new SearchExternalTitlesQuery(" villeneuve "), CancellationToken.None);

        results.Should().HaveCount(2);
        results[0].CatalogMediaId.Should().Be(mediaId);
        results[1].InWishes.Should().BeTrue();
    }

    [Test]
    public async Task Search_ShouldReturnNothing_WhenTheQueryIsTooShort()
    {
        var handler = new SearchExternalTitlesQueryHandler(_bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.Music, _bed.Identifiers, _bed.States);

        var results = await handler.Handle(new SearchExternalTitlesQuery("a"), CancellationToken.None);

        results.Should().BeEmpty();
        await _bed.Provider.DidNotReceive().SearchAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Search_ShouldRefuse_WhenDiscoverIsOff_EvenWhenRequestsAreOn()
    {
        _bed.Settings = new DiscoverySettingsDto { DiscoverEnabled = false, RequestsEnabled = true };
        var handler = new SearchExternalTitlesQueryHandler(_bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.Music, _bed.Identifiers, _bed.States);

        var act = () => handler.Handle(new SearchExternalTitlesQuery("dune"), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }
}
