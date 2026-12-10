using K7.Server.Application.Features.MediaRequests.Commands.UpdateLibraryDestinations;
using K7.Server.Application.Features.MediaRequests.Queries.GetRequestDestinations;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.EntityFrameworkCore;
using ValidationException = K7.Server.Application.Common.Exceptions.ValidationException;

namespace K7.Server.Application.UnitTests.Features.MediaRequests;

[TestFixture]
public class LibraryDestinationSettingsTests
{
    private DiscoveryTestBed _bed = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new DiscoveryTestBed();
        _bed.Settings = new DiscoverySettingsDto
        {
            Services =
            [
                new MediaServiceDto { Id = "radarr", Kind = MediaServiceKinds.Radarr, Name = "Radarr", BaseUrl = "http://radarr:7878", ApiKey = "movie-key" },
                new MediaServiceDto { Id = "radarr-2", Kind = MediaServiceKinds.Radarr, Name = "Radarr 4K", BaseUrl = "http://radarr-4k:7878", ApiKey = "uhd-key" },
                new MediaServiceDto { Id = "sonarr", Kind = MediaServiceKinds.Sonarr, Name = "Sonarr", BaseUrl = "http://sonarr:8989", ApiKey = "tv-key" },
                new MediaServiceDto { Id = "lidarr", Kind = MediaServiceKinds.Lidarr, Name = "Lidarr", BaseUrl = "http://lidarr:8686", ApiKey = "music-key" }
            ]
        };
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private Guid AddPeer()
    {
        var peer = new K7.Server.Domain.Entities.Federation.PeerServer { Id = Guid.NewGuid(), Name = "Friend", BaseUrl = "https://friend.test" };
        _bed.Context.PeerServers.Add(peer);
        return peer.Id;
    }

    private UpdateLibraryDestinationsCommandHandler Handler() => new(_bed.Context, _bed.SettingsService);

    private static LibraryDestinationDto Destination(Guid libraryId, string serviceId = "radarr", bool isDefault = false) =>
        new() { LibraryId = libraryId, ServiceId = serviceId, RootFolderPath = " /movies ", QualityProfileId = 4, QualityProfileName = " HD ", IsDefault = isDefault };

    private Task<List<K7.Server.Domain.Entities.Discovery.LibraryRequestDestination>> SavedAsync() =>
        _bed.Context.LibraryRequestDestinations.AsNoTracking().ToListAsync();

    private static bool IsValid(UpdateLibraryDestinationsCommand command) =>
        new UpdateLibraryDestinationsCommandValidator().Validate(command).IsValid;

    [Test]
    public async Task Update_ShouldReplaceTheDestinationsOfTheType_AndMakeTheFirstTheDefault_WhenNoneIsMarked()
    {
        var films = _bed.AddLibrary("Films", LibraryMediaType.Movie);
        var uhd = _bed.AddLibrary("Films 4K", LibraryMediaType.Movie);
        var shows = _bed.AddLibrary("Shows", LibraryMediaType.Serie);
        var old = _bed.AddLibrary("Old", LibraryMediaType.Movie);
        _bed.AddDestination(old.Id, LibraryMediaType.Movie, "radarr", isDefault: true);
        _bed.AddDestination(shows.Id, LibraryMediaType.Serie, "sonarr", isDefault: true);
        await _bed.SaveAsync();

        await Handler().Handle(
            new UpdateLibraryDestinationsCommand(LibraryMediaType.Movie, [Destination(films.Id), Destination(uhd.Id, "radarr-2")]),
            CancellationToken.None);

        var saved = await SavedAsync();
        saved.Select(d => d.LibraryId).Should().BeEquivalentTo([shows.Id, films.Id, uhd.Id], "a library left out is unlinked, another type is untouched");
        var first = saved.Single(d => d.LibraryId == films.Id);
        first.IsDefault.Should().BeTrue();
        first.RootFolderPath.Should().Be("/movies");
        first.QualityProfileName.Should().Be("HD");
        first.SeriesType.Should().BeNull("only Sonarr has a series type");
        saved.Single(d => d.LibraryId == uhd.Id).IsDefault.Should().BeFalse();
    }

    [Test]
    public async Task Update_ShouldMoveTheDefault_AndKeepTheRowOfALibraryThatStays()
    {
        var films = _bed.AddLibrary("Films", LibraryMediaType.Movie);
        var uhd = _bed.AddLibrary("Films 4K", LibraryMediaType.Movie);
        var kept = _bed.AddDestination(films.Id, LibraryMediaType.Movie, "radarr", isDefault: true);
        await _bed.SaveAsync();

        await Handler().Handle(
            new UpdateLibraryDestinationsCommand(LibraryMediaType.Movie, [Destination(films.Id), Destination(uhd.Id, "radarr-2", isDefault: true)]),
            CancellationToken.None);

        var saved = await SavedAsync();
        saved.Single(d => d.LibraryId == films.Id).Id.Should().Be(kept.Id);
        saved.Single(d => d.IsDefault).LibraryId.Should().Be(uhd.Id);
    }

    [Test]
    public async Task Update_ShouldKeepTheSeriesTypeForSonarr_AndTheMetadataProfileForLidarr()
    {
        var shows = _bed.AddLibrary("Anime", LibraryMediaType.Serie);
        var music = _bed.AddLibrary("Music", LibraryMediaType.Music);
        await _bed.SaveAsync();

        await Handler().Handle(
            new UpdateLibraryDestinationsCommand(LibraryMediaType.Serie,
                [Destination(shows.Id, "sonarr") with { SeriesType = "anime", MetadataProfileId = 3 }]),
            CancellationToken.None);
        await Handler().Handle(
            new UpdateLibraryDestinationsCommand(LibraryMediaType.Music,
                [Destination(music.Id, "lidarr") with { MetadataProfileId = 2, SeriesType = "anime" }]),
            CancellationToken.None);

        var saved = await SavedAsync();
        var anime = saved.Single(d => d.LibraryId == shows.Id);
        anime.SeriesType.Should().Be("anime");
        anime.MetadataProfileId.Should().BeNull();
        var albums = saved.Single(d => d.LibraryId == music.Id);
        albums.MetadataProfileId.Should().Be(2);
        albums.SeriesType.Should().BeNull();
    }

    [Test]
    public async Task Update_ShouldRefuseAFederatedLibrary_ALibraryOfAnotherType_AndAServiceThatCannotFillIt()
    {
        var shows = _bed.AddLibrary("Shows", LibraryMediaType.Serie);
        var peer = _bed.AddLibrary("Friend's films", LibraryMediaType.Movie, peerServerId: AddPeer());
        var films = _bed.AddLibrary("Films", LibraryMediaType.Movie);
        await _bed.SaveAsync();

        var act = () => Handler().Handle(
            new UpdateLibraryDestinationsCommand(LibraryMediaType.Movie,
                [Destination(shows.Id), Destination(peer.Id), Destination(films.Id, "sonarr")]),
            CancellationToken.None);

        var refused = await act.Should().ThrowAsync<ValidationException>();
        refused.Which.Errors.Keys.Should().BeEquivalentTo("Destinations[0].LibraryId", "Destinations[1].LibraryId", "Destinations[2].ServiceId");
        (await SavedAsync()).Should().BeEmpty();
    }

    [Test]
    public async Task Update_ShouldRefuseLidarrWithoutAMetadataProfile()
    {
        var music = _bed.AddLibrary("Music", LibraryMediaType.Music);
        await _bed.SaveAsync();

        var act = () => Handler().Handle(
            new UpdateLibraryDestinationsCommand(LibraryMediaType.Music, [Destination(music.Id, "lidarr")]),
            CancellationToken.None);

        (await act.Should().ThrowAsync<ValidationException>()).Which.Errors.Should().ContainKey("Destinations[0].MetadataProfileId");
    }

    [Test]
    public void Validator_ShouldRefuseTwoDefaults_TheSameLibraryTwice_AndIncompleteDestinations()
    {
        var id = Guid.NewGuid();
        var other = Guid.NewGuid();

        IsValid(new(LibraryMediaType.Movie, [Destination(id, isDefault: true), Destination(other, isDefault: true)])).Should().BeFalse();
        IsValid(new(LibraryMediaType.Movie, [Destination(id), Destination(id)])).Should().BeFalse();
        IsValid(new(LibraryMediaType.Movie, [Destination(id) with { RootFolderPath = " " }])).Should().BeFalse();
        IsValid(new(LibraryMediaType.Movie, [Destination(id) with { QualityProfileId = 0 }])).Should().BeFalse();
        IsValid(new(LibraryMediaType.Movie, [Destination(id) with { SeriesType = "weekly" }])).Should().BeFalse();
        IsValid(new(LibraryMediaType.Movie, [Destination(id) with { ServiceId = "Radarr 4K" }])).Should().BeFalse();
        IsValid(new(LibraryMediaType.Movie, [])).Should().BeTrue("no library linked: the type is handled by hand");
        IsValid(new(LibraryMediaType.Movie, [Destination(id, isDefault: true), Destination(other)])).Should().BeTrue();
    }

    [Test]
    public async Task Get_ShouldListEveryLibraryWithItsDestination_AndTheServicesWithoutTheirKeys()
    {
        var films = _bed.AddLibrary("Films", LibraryMediaType.Movie);
        _bed.AddLibrary("Anime", LibraryMediaType.Serie);
        _bed.AddLibrary("Friend's films", LibraryMediaType.Movie, peerServerId: AddPeer());
        _bed.AddDestination(films.Id, LibraryMediaType.Movie, "radarr", isDefault: true, rootFolder: "/movies", qualityProfileId: 4, qualityProfileName: "HD");
        await _bed.SaveAsync();

        var sent = await new GetRequestDestinationsQueryHandler(_bed.Context, _bed.SettingsService)
            .Handle(new GetRequestDestinationsQuery(), CancellationToken.None);

        // The catalog of the test bed has a library of its own, "Movies".
        sent.Libraries.Select(l => l.Title).Should().Equal("Anime", "Films", "Friend's films", "Movies");
        sent.Libraries[1].Destination.Should().Be(new LibraryDestinationDto
        {
            LibraryId = films.Id,
            ServiceId = "radarr",
            RootFolderPath = "/movies",
            QualityProfileId = 4,
            QualityProfileName = "HD",
            IsDefault = true
        });
        sent.Libraries[2].IsFederated.Should().BeTrue();
        sent.Libraries[0].Destination.Should().BeNull();
        sent.Services.Should().HaveCount(4).And.OnlyContain(s => s.ApiKey == string.Empty && s.HasApiKey);
    }
}
