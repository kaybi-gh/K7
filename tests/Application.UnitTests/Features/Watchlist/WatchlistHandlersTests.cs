using Ardalis.GuardClauses;
using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Features.Watchlist.Commands.AddWatchlistItem;
using K7.Server.Application.Features.Watchlist.Commands.RemoveWatchlistItem;
using K7.Server.Application.Features.Watchlist.Queries.GetMyWatchlist;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.UnitTests.Features.Watchlist;

[TestFixture]
public class WatchlistHandlersTests
{
    private DiscoveryTestBed _bed = null!;
    private AddWatchlistItemCommandHandler _add = null!;
    private RemoveWatchlistItemCommandHandler _remove = null!;
    private GetMyWatchlistQueryHandler _get = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new DiscoveryTestBed();
        _add = new AddWatchlistItemCommandHandler(_bed.Context, _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.Time);
        _remove = new RemoveWatchlistItemCommandHandler(_bed.Context, _bed.CurrentUser);
        _get = new GetMyWatchlistQueryHandler(_bed.Context, _bed.CurrentUser, _bed.Access, _bed.States);
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public async Task Add_ShouldKeepTheTitleWithWhatTheProviderSaysOfIt()
    {
        _bed.AddTitle(MediaType.Serie, "10", "Severance");

        var id = await _add.Handle(new AddWatchlistItemCommand(MediaType.Serie, "10"), CancellationToken.None);

        var item = await _bed.Context.WatchlistItems.SingleAsync();
        item.Id.Should().Be(id);
        item.UserId.Should().Be(_bed.UserId);
        item.MediaType.Should().Be(MediaType.Serie);
        item.ProviderName.Should().Be("tmdb");
        item.Title.Should().Be("Severance");
        item.ReleaseYear.Should().Be(2024);
        item.PosterUrl.Should().Be("https://img/10.jpg");
        item.AddedAt.Should().Be(_bed.Time.GetUtcNow());
    }

    [Test]
    public async Task Add_ShouldChangeNothing_WhenTheTitleIsAlreadyKept()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");

        var first = await _add.Handle(new AddWatchlistItemCommand(MediaType.Movie, "10"), CancellationToken.None);
        var second = await _add.Handle(new AddWatchlistItemCommand(MediaType.Movie, "10"), CancellationToken.None);

        second.Should().Be(first);
        (await _bed.Context.WatchlistItems.CountAsync()).Should().Be(1);
    }

    [Test]
    public async Task Add_ShouldKeepAMovieAndAShowApart_WhenTheyShareANumber()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        _bed.AddTitle(MediaType.Serie, "10", "Dune: Prophecy");

        await _add.Handle(new AddWatchlistItemCommand(MediaType.Movie, "10"), CancellationToken.None);
        await _add.Handle(new AddWatchlistItemCommand(MediaType.Serie, "10"), CancellationToken.None);

        (await _bed.Context.WatchlistItems.CountAsync()).Should().Be(2);
    }

    [Test]
    public async Task Add_ShouldRefuse_WhenTheWatchlistIsSwitchedOff()
    {
        _bed.Settings = new DiscoverySettingsDto { WatchlistEnabled = false };
        _bed.AddTitle(MediaType.Movie, "10", "Dune");

        var act = () => _add.Handle(new AddWatchlistItemCommand(MediaType.Movie, "10"), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }

    [Test]
    public async Task Add_ShouldRefuse_WhenTheTitleIsAboveTheAgeOfTheViewer()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Horror", contentRating: "R");
        var user = await _bed.Context.Users.FindAsync(_bed.UserId);
        user!.AgeRestrictionEnabled = true;
        user.DateOfBirth = new DateOnly(2014, 1, 1);
        await _bed.SaveAsync();

        var act = () => _add.Handle(new AddWatchlistItemCommand(MediaType.Movie, "10"), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }

    [Test]
    public async Task Add_ShouldThrowNotFound_WhenTheProviderDoesNotKnowTheTitle()
    {
        var act = () => _add.Handle(new AddWatchlistItemCommand(MediaType.Movie, "404"), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Test]
    public async Task Remove_ShouldOnlyTouchTheListOfTheUser()
    {
        var otherUser = _bed.Catalog.AddOtherUser();
        _bed.AddWatchlistItem(MediaType.Movie, "10");
        _bed.AddWatchlistItem(MediaType.Movie, "10", otherUser);
        await _bed.SaveAsync();

        await _remove.Handle(new RemoveWatchlistItemCommand(MediaType.Movie, "10"), CancellationToken.None);

        var left = await _bed.Context.WatchlistItems.SingleAsync();
        left.UserId.Should().Be(otherUser);
    }

    [Test]
    public async Task Remove_ShouldWork_WhenTheWatchlistIsSwitchedOff()
    {
        _bed.Settings = new DiscoverySettingsDto { WatchlistEnabled = false };
        _bed.AddWatchlistItem(MediaType.Movie, "10");
        await _bed.SaveAsync();

        await _remove.Handle(new RemoveWatchlistItemCommand(MediaType.Movie, "10"), CancellationToken.None);

        (await _bed.Context.WatchlistItems.AnyAsync()).Should().BeFalse();
    }

    [Test]
    public async Task Remove_ShouldDoNothing_WhenTheTitleIsNotKept()
    {
        var act = () => _remove.Handle(new RemoveWatchlistItemCommand(MediaType.Movie, "10"), CancellationToken.None);

        await act.Should().NotThrowAsync();
    }

    [Test]
    public async Task Get_ShouldListTheLatestFirst_WithWhatTheServerKnowsOfEachTitle()
    {
        _bed.AddWatchlistItem(MediaType.Movie, "10");
        _bed.Time.Advance(TimeSpan.FromHours(1));
        _bed.AddWatchlistItem(MediaType.Movie, "11");
        _bed.Time.Advance(TimeSpan.FromHours(1));
        _bed.AddWatchlistItem(MediaType.Serie, "12");
        _bed.AddWatchlistItem(MediaType.Movie, "99", _bed.Catalog.AddOtherUser());
        var mediaId = _bed.AddCatalogMovie("Dune", "10");
        _bed.AddRequest(MediaType.Movie, "11", MediaRequestStatus.Approved);
        await _bed.SaveAsync();

        var items = await _get.Handle(new GetMyWatchlistQuery(), CancellationToken.None);

        items.Select(i => i.ExternalId).Should().Equal("12", "11", "10");
        items[0].CatalogMediaId.Should().BeNull();
        items[0].RequestStatus.Should().BeNull();
        items[1].RequestStatus.Should().Be(MediaRequestStatus.Approved);
        items[2].CatalogMediaId.Should().Be(mediaId);
    }

    [Test]
    public async Task Get_ShouldReturnNothing_WhenTheWatchlistIsSwitchedOff()
    {
        _bed.Settings = new DiscoverySettingsDto { WatchlistEnabled = false };
        _bed.AddWatchlistItem(MediaType.Movie, "10");
        await _bed.SaveAsync();

        var items = await _get.Handle(new GetMyWatchlistQuery(), CancellationToken.None);

        items.Should().BeEmpty();
    }

    [TestCase(MediaType.MusicTrack, "10", false)]
    [TestCase(MediaType.Movie, "", false)]
    [TestCase(MediaType.Movie, "10", true)]
    [TestCase(MediaType.Serie, "10", true)]
    [TestCase(MediaType.MusicAlbum, "10", true)]
    [TestCase(MediaType.MusicArtist, "10", true)]
    public void Validator_ShouldOnlyTakeATitleThatCanBeKeptWithAnIdentifier(MediaType mediaType, string externalId, bool expected)
    {
        var result = new AddWatchlistItemCommandValidator().Validate(new AddWatchlistItemCommand(mediaType, externalId));

        result.IsValid.Should().Be(expected);
    }
}
