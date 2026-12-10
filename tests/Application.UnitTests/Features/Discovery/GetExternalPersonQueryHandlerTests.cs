using Ardalis.GuardClauses;
using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Queries.GetExternalPerson;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.UnitTests.Features.Discovery;

[TestFixture]
public class GetExternalPersonQueryHandlerTests
{
    private const string PersonId = "137427";

    private DiscoveryTestBed _bed = null!;
    private GetExternalPersonQueryHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new DiscoveryTestBed();
        _handler = new GetExternalPersonQueryHandler(
            _bed.Context, _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.States);
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private void SetPerson(bool adult = false) =>
        _bed.Provider.GetPersonAsync(PersonId, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new ExternalPerson(
                PersonId,
                "Denis Villeneuve",
                "https://img/denis.jpg",
                "Born in Quebec.",
                new DateOnly(1967, 10, 3),
                null,
                "Becancour, Quebec",
                adult));

    private void SetTitles(params ExternalTitle[] titles) =>
        _bed.Provider.GetPersonTitlesAsync(PersonId, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ExternalTitle>>(titles));

    private Task<ExternalPersonDto> HandleAsync() =>
        _handler.Handle(new GetExternalPersonQuery(PersonId), CancellationToken.None);

    [Test]
    public async Task Handle_ShouldDescribeAPersonTheServerDoesNotHave()
    {
        SetPerson();
        SetTitles();

        var person = await HandleAsync();

        person.Name.Should().Be("Denis Villeneuve");
        person.PictureUrl.Should().Be("https://img/denis.jpg");
        person.Biography.Should().Be("Born in Quebec.");
        person.Birthday.Should().Be(new DateOnly(1967, 10, 3));
        person.BirthPlace.Should().Be("Becancour, Quebec");
        person.CatalogPersonId.Should().BeNull();
        person.Titles.Should().BeEmpty();
    }

    [Test]
    public async Task Handle_ShouldSayWhatTheServerKnowsOfEachTitle()
    {
        SetPerson();
        var onServer = _bed.AddTitle(MediaType.Movie, "10", "Dune");
        var requested = _bed.AddTitle(MediaType.Movie, "11", "Arrival");
        var kept = _bed.AddTitle(MediaType.Serie, "12", "Dune: Prophecy");
        var plain = _bed.AddTitle(MediaType.Movie, "13", "Sicario");
        SetTitles(onServer, requested, kept, plain);
        var mediaId = _bed.AddCatalogMovie("Dune", "10");
        _bed.AddRequest(MediaType.Movie, "11", MediaRequestStatus.Approved);
        _bed.AddWish(MediaType.Serie, "12");
        await _bed.SaveAsync();

        var person = await HandleAsync();

        person.Titles.Select(t => t.Title).Should().Equal("Dune", "Arrival", "Dune: Prophecy", "Sicario");
        person.Titles[0].CatalogMediaId.Should().Be(mediaId);
        person.Titles[1].RequestStatus.Should().Be(MediaRequestStatus.Approved);
        person.Titles[2].InWishes.Should().BeTrue();
        person.Titles[3].Should().BeEquivalentTo(
            new { CatalogMediaId = (Guid?)null, InWishes = false, RequestStatus = (MediaRequestStatus?)null });
    }

    [Test]
    public async Task Handle_ShouldLeaveOutAdultTitles_AndTheOnesAboveTheAgeOfTheViewer()
    {
        SetPerson();
        SetTitles(
            _bed.AddTitle(MediaType.Movie, "1", "Adult", adult: true),
            _bed.AddTitle(MediaType.Movie, "2", "Mature", contentRating: "R"),
            _bed.AddTitle(MediaType.Movie, "3", "Family", contentRating: "G"));
        var user = await _bed.Context.Users.FindAsync(_bed.UserId);
        user!.DateOfBirth = new DateOnly(2016, 1, 1);
        user.AgeRestrictionEnabled = true;
        await _bed.SaveAsync();

        var person = await HandleAsync();

        person.Titles.Select(t => t.ExternalId).Should().Equal("3");
    }

    [Test]
    public async Task Handle_ShouldPointToTheCatalog_WhenTheServerHasThePerson()
    {
        SetPerson();
        SetTitles();
        var catalogPersonId = _bed.Catalog.AddPerson("Denis Villeneuve");
        _bed.Context.ExternalIds.Add(new ExternalId { Id = Guid.NewGuid(), PersonId = catalogPersonId, ProviderName = "tmdb", Value = PersonId });
        await _bed.SaveAsync();

        var person = await HandleAsync();

        person.CatalogPersonId.Should().Be(catalogPersonId);
    }

    [Test]
    public async Task Handle_ShouldNotTakeAMovieForThePerson_WhenTheyShareANumber()
    {
        SetPerson();
        SetTitles();
        _bed.AddCatalogMovie("Some movie", PersonId);
        await _bed.SaveAsync();

        var person = await HandleAsync();

        person.CatalogPersonId.Should().BeNull();
    }

    [Test]
    public async Task Handle_ShouldSayNotFound_WhenTheProviderDoesNotKnowThePerson()
    {
        var act = HandleAsync;

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Test]
    public async Task Handle_ShouldSayNotFound_WhenThePersonIsFromAdultTitles()
    {
        SetPerson(adult: true);

        var act = HandleAsync;

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Test]
    public async Task Handle_ShouldSayNotFound_WhenTheProviderDoesNotAnswer()
    {
        _bed.Provider.GetPersonAsync(PersonId, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns<ExternalPerson?>(_ => throw new HttpRequestException("down"));

        var act = HandleAsync;

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Test]
    public async Task Handle_ShouldRefuse_WhenTheAccountMayNotBrowse()
    {
        SetPerson();
        // A guest keeps no collection: titles outside the catalog stay closed to it.
        _bed.SetRole(Roles.Guest);

        var act = HandleAsync;

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }

    [Test]
    public async Task Handle_ShouldAskTheProviderOnce_WhenThePageIsOpenedAgain()
    {
        SetPerson();
        SetTitles();

        await HandleAsync();
        await HandleAsync();

        await _bed.Provider.Received(1).GetPersonAsync(PersonId, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_ShouldRefuse_WhenMoviesAndSeriesAreOutOfDiscover()
    {
        SetPerson();
        SetTitles();
        _bed.Settings = _bed.Settings with { MovieDiscoverEnabled = false, SerieDiscoverEnabled = false };

        var act = HandleAsync;

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }

    [Test]
    public async Task Handle_ShouldOnlyListTheKindsInDiscover()
    {
        SetPerson();
        SetTitles(_bed.AddTitle(MediaType.Movie, "10", "Dune"), _bed.AddTitle(MediaType.Serie, "12", "Dune: Prophecy"));
        _bed.Settings = _bed.Settings with { SerieDiscoverEnabled = false };

        var person = await HandleAsync();

        person.Titles.Select(t => t.ExternalId).Should().Equal("10");
    }
}
