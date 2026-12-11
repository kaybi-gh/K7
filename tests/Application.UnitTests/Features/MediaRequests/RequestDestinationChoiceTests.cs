using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.MediaRequests.Commands.CreateMediaRequest;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Features.MediaRequests;

/// <summary>The libraries a requester may send a title to, and the one a request gets.</summary>
[TestFixture]
public class RequestDestinationChoiceTests
{
    private DiscoveryTestBed _bed = null!;
    private CreateMediaRequestCommandHandler _create = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new DiscoveryTestBed();
        var events = new MediaRequestEventPublisher(
            _bed.Names, Substitute.For<IDomainEventPublisher>(), NullLogger<MediaRequestEventPublisher>.Instance);
        _create = new CreateMediaRequestCommandHandler(
            _bed.Context, _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.States, _bed.Quota, _bed.Policy, _bed.Seasons,
            _bed.SerieFollows, _bed.Processor, _bed.Gate, _bed.Submissions, events, _bed.Destinations, _bed.SettingsService, _bed.Time, _bed.Names);
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private Task<RequestDestinationChoice> ChoiceAsync(MediaType mediaType, string externalId, string? artistExternalId = null) =>
        _bed.Destinations.GetChoiceAsync(
            _bed.UserId,
            mediaType,
            mediaType is MediaType.MusicAlbum or MediaType.MusicArtist ? DiscoveryTestBed.MusicProviderName : "tmdb",
            externalId,
            artistExternalId);

    private void Hide(Guid libraryId) =>
        _bed.Context.UserLibraryExclusions.Add(new UserLibraryExclusion
        {
            Id = Guid.NewGuid(),
            UserId = _bed.UserId,
            LibraryId = libraryId,
            IsAdminExcluded = true
        });

    /// <summary>Films (default, HD), Films 4K (UHD), Shorts not linked.</summary>
    private async Task<(Guid Films, Guid Uhd, Guid Shorts)> MoviesAsync()
    {
        var films = _bed.AddLibrary("Films", LibraryMediaType.Movie);
        var uhd = _bed.AddLibrary("Films 4K", LibraryMediaType.Movie);
        var shorts = _bed.AddLibrary("Shorts", LibraryMediaType.Movie);
        _bed.AddDestination(films.Id, LibraryMediaType.Movie, "radarr", isDefault: true, qualityProfileId: 4, qualityProfileName: "HD");
        _bed.AddDestination(uhd.Id, LibraryMediaType.Movie, "radarr-2", qualityProfileId: 9, qualityProfileName: "UHD");
        await _bed.SaveAsync();
        return (films.Id, uhd.Id, shorts.Id);
    }

    [Test]
    public async Task Choice_ShouldOfferTheLinkedLibraries_TheDefaultFirst()
    {
        var (films, uhd, _) = await MoviesAsync();

        var choice = await ChoiceAsync(MediaType.Movie, "603");

        choice.Blocked.Should().BeFalse();
        choice.Libraries.Should().Equal(
            new RequestDestinationDto { LibraryId = films, Title = "Films", IsDefault = true },
            new RequestDestinationDto { LibraryId = uhd, Title = "Films 4K" });
    }

    [Test]
    public async Task Choice_ShouldLeaveOutTheLibrariesHiddenFromTheAccount_AndBlockWhenAllAre()
    {
        var (films, uhd, _) = await MoviesAsync();
        Hide(films);
        await _bed.SaveAsync();

        (await ChoiceAsync(MediaType.Movie, "603")).Libraries.Select(l => l.LibraryId).Should().Equal(uhd);

        Hide(uhd);
        await _bed.SaveAsync();
        var choice = await ChoiceAsync(MediaType.Movie, "603");
        choice.Blocked.Should().BeTrue();
        choice.Libraries.Should().BeEmpty();
    }

    [Test]
    public async Task Choice_ShouldOfferNothingAndBlockNothing_WhenTheKindHasNoLibraryLinked()
    {
        _bed.AddLibrary("Films", LibraryMediaType.Movie);
        await _bed.SaveAsync();

        var choice = await ChoiceAsync(MediaType.Movie, "603");

        choice.Should().Be(RequestDestinationChoice.None);
    }

    [Test]
    public async Task Choice_ShouldImposeTheLibraryOfASerieOfTheCatalog_WithTheReason()
    {
        var shows = _bed.AddLibrary("Shows", LibraryMediaType.Serie);
        _bed.AddDestination(shows.Id, LibraryMediaType.Serie, "sonarr", isDefault: true);
        _bed.AddDestination(_bed.Catalog.LibraryId, LibraryMediaType.Serie, "sonarr-2");
        _bed.AddCatalogSerie("Severance", "95396", (1, 2));
        await _bed.SaveAsync();

        var choice = await ChoiceAsync(MediaType.Serie, "95396");

        choice.Libraries.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            LibraryId = _bed.Catalog.LibraryId,
            LockedReason = RequestDestinationLocks.SerieInCatalog
        });
        (await ChoiceAsync(MediaType.Serie, "1399")).Libraries.Should().HaveCount(2, "a series the catalog does not have is free");
    }

    [Test]
    public async Task Choice_ShouldBlock_WhenTheLibraryOfTheSerieIsHiddenFromTheAccount()
    {
        var shows = _bed.AddLibrary("Shows", LibraryMediaType.Serie);
        _bed.AddDestination(shows.Id, LibraryMediaType.Serie, "sonarr", isDefault: true);
        _bed.AddDestination(_bed.Catalog.LibraryId, LibraryMediaType.Serie, "sonarr-2");
        _bed.AddCatalogSerie("Severance", "95396", (1, 2));
        Hide(_bed.Catalog.LibraryId);
        await _bed.SaveAsync();

        var choice = await ChoiceAsync(MediaType.Serie, "95396");

        choice.Blocked.Should().BeTrue("the series belongs to a library the account may not send to");
        choice.Libraries.Should().BeEmpty("the name of a hidden library is not given");
    }

    [Test]
    public async Task Choice_ShouldImposeTheLibraryOfTheArtist_ForAnAlbumOfAnArtistTheServerHas()
    {
        var music = _bed.AddLibrary("Music", LibraryMediaType.Music);
        _bed.AddDestination(music.Id, LibraryMediaType.Music, "lidarr", isDefault: true, metadataProfileId: 1);
        _bed.AddDestination(_bed.Catalog.LibraryId, LibraryMediaType.Music, "lidarr", metadataProfileId: 1);
        var artist = _bed.Catalog.AddArtist("Daft Punk");
        _bed.Catalog.AddExternalId(artist, DiscoveryTestBed.MusicProviderName, "daft");
        _bed.AddCatalogAlbum("Discovery", "disc", artist);
        await _bed.SaveAsync();

        var album = await ChoiceAsync(MediaType.MusicAlbum, "ram", artistExternalId: "daft");
        var whole = await ChoiceAsync(MediaType.MusicArtist, "daft");

        album.Libraries.Should().ContainSingle().Which.LockedReason.Should().Be(RequestDestinationLocks.ArtistInCatalog);
        album.Libraries[0].LibraryId.Should().Be(_bed.Catalog.LibraryId);
        whole.Libraries.Should().ContainSingle().Which.LibraryId.Should().Be(_bed.Catalog.LibraryId);
    }

    [Test]
    public async Task Choice_ShouldNotImpose_WhenTheLibraryOfTheTitleIsNotLinked()
    {
        var shows = _bed.AddLibrary("Shows", LibraryMediaType.Serie);
        _bed.AddDestination(shows.Id, LibraryMediaType.Serie, "sonarr", isDefault: true);
        _bed.AddCatalogSerie("Severance", "95396", (1, 2));
        await _bed.SaveAsync();

        var choice = await ChoiceAsync(MediaType.Serie, "95396");

        choice.Libraries.Should().ContainSingle().Which.LockedReason.Should().BeNull();
    }

    [Test]
    public async Task Create_ShouldSendTheTitleToTheChosenLibrary_WithItsProfile()
    {
        var (_, uhd, _) = await MoviesAsync();
        _bed.AddTitle(MediaType.Movie, "603", "The Matrix");

        await _create.Handle(
            new CreateMediaRequestCommand(MediaType.Movie, "603", new MediaRequestOptions { LibraryId = uhd }), CancellationToken.None);

        var request = await _bed.Context.MediaRequests.SingleAsync();
        request.DestinationLibraryId.Should().Be(uhd);
        request.QualityProfileId.Should().Be(9);
        request.QualityProfileName.Should().Be("UHD");
    }

    [Test]
    public async Task Create_ShouldRefuseALibraryNotOffered()
    {
        var (_, _, shorts) = await MoviesAsync();
        _bed.AddTitle(MediaType.Movie, "603", "The Matrix");

        var act = () => _create.Handle(
            new CreateMediaRequestCommand(MediaType.Movie, "603", new MediaRequestOptions { LibraryId = shorts }), CancellationToken.None);

        (await act.Should().ThrowAsync<UnprocessableEntityException>()).Which.Message.Should().Be(MediaRequestErrorCodes.DestinationNotAvailable);
        (await _bed.Context.MediaRequests.CountAsync()).Should().Be(0);
    }

    [Test]
    public async Task Create_ShouldBeRefused_WhenEveryLinkedLibraryIsHiddenFromTheAccount()
    {
        var (films, uhd, _) = await MoviesAsync();
        Hide(films);
        Hide(uhd);
        await _bed.SaveAsync();
        _bed.AddTitle(MediaType.Movie, "603", "The Matrix");

        var act = () => _create.Handle(new CreateMediaRequestCommand(MediaType.Movie, "603"), CancellationToken.None);

        (await act.Should().ThrowAsync<UnprocessableEntityException>()).Which.Message.Should().Be(MediaRequestErrorCodes.DestinationNotAvailable);
    }
}
