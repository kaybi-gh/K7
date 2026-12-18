using Ardalis.GuardClauses;
using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Queries.GetExternalTitle;
using K7.Server.Application.Features.Discovery.Queries.SearchExternalTitles;
using K7.Server.Application.Features.MediaRequests.Commands.CreateMediaRequest;
using K7.Server.Application.Features.MediaRequests.Queries.GetMyMediaRequests;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Features.MediaRequests;

/// <summary>Requests for an album and for a whole artist, from the request to the catalog.</summary>
[TestFixture]
public class MusicRequestsTests
{
    private const string Artist = "056e4f3e-d505-4dad-8ec1-d04f521cbb56";
    private const string Discovery = "48117b90-a16e-34ca-a514-19c702df1158";
    private const string Homework = "00054665-89fb-3cdb-8f1c-f8d1c3f7a5a1";
    private const string Alive = "5a3ad4d2-9fa4-3e0d-8c1a-000000000003";
    private const string Musique = "5a3ad4d2-9fa4-3e0d-8c1a-000000000004";
    private const string OneMoreTime = "5a3ad4d2-9fa4-3e0d-8c1a-000000000005";
    private const string Upcoming = "5a3ad4d2-9fa4-3e0d-8c1a-000000000006";

    private DiscoveryTestBed _bed = null!;
    private CreateMediaRequestCommandHandler _create = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new DiscoveryTestBed();
        var events = new MediaRequestEventPublisher(
            _bed.Names,
            Substitute.For<IDomainEventPublisher>(),
            NullLogger<MediaRequestEventPublisher>.Instance);
        _create = new CreateMediaRequestCommandHandler(
            _bed.Context, _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.States, _bed.Quota, _bed.Policy, _bed.Seasons, _bed.SerieFollows, _bed.Processor, _bed.Gate, _bed.Submissions, events, _bed.Destinations, _bed.SettingsService, _bed.Time, _bed.Names);
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private IMediaRequestFulfiller AddLidarr()
    {
        var fulfiller = Substitute.For<IMediaRequestFulfiller>();
        fulfiller.Name.Returns("lidarr");
        fulfiller.Supports(Arg.Any<MediaType>())
            .Returns(call => call.Arg<MediaType>() is MediaType.MusicAlbum or MediaType.MusicArtist);
        fulfiller.SubmitAsync(Arg.Any<FulfillmentTarget>(), Arg.Any<CancellationToken>()).Returns("77");
        _bed.Fulfillers.Add(fulfiller);
        return fulfiller;
    }

    /// <summary>An artist with two albums, an EP, a single, a live album and an album announced for next year.</summary>
    private void AddDiscography()
    {
        _bed.AddMusicArtist(Artist, "Daft Punk");
        var releases = new[]
        {
            _bed.AddMusicAlbum(Discovery, "Discovery", Artist),
            _bed.AddMusicAlbum(Homework, "Homework", Artist),
            _bed.AddMusicAlbum(Musique, "Musique Vol. 1", Artist, kind: MusicReleaseKinds.Ep),
            _bed.AddMusicAlbum(OneMoreTime, "One More Time", Artist, kind: MusicReleaseKinds.Single),
            _bed.AddMusicAlbum(Alive, "Alive 2007", Artist, kind: MusicReleaseKinds.Other),
            _bed.AddMusicAlbum(Upcoming, "Next", Artist, releaseDate: new DateOnly(2027, 1, 1))
        };
        _bed.SetReleases(Artist, releases);
    }

    private MediaRequest AddChild(MediaRequest parent, string externalId, MediaRequestStatus status = MediaRequestStatus.Approved)
    {
        var child = _bed.AddRequest(MediaType.MusicAlbum, externalId, status);
        child.ParentRequestId = parent.Id;
        return child;
    }

    [Test]
    public async Task Create_ShouldHandAnAlbumOverWithItsMusicBrainzIdentifiers()
    {
        _bed.Settings = _bed.Settings with { DefaultRequestRights = new() { AutoApproval = [.. MediaRequestRights.AutoApproval] } };
        var lidarr = AddLidarr();
        _bed.AddMusicAlbum(Discovery, "Discovery", Artist);

        var dto = await _create.Handle(new CreateMediaRequestCommand(MediaType.MusicAlbum, Discovery), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Approved);
        dto.Subtitle.Should().Be("Daft Punk");
        dto.ReleaseKind.Should().Be(MusicReleaseKinds.Album);
        dto.Fulfiller.Should().Be("lidarr");
        var request = await _bed.Context.MediaRequests.SingleAsync();
        request.ProviderName.Should().Be(DiscoveryTestBed.MusicProviderName);
        request.ArtistExternalId.Should().Be(Artist);
        request.FulfillerReference.Should().Be("77");
        await lidarr.Received(1).SubmitAsync(
            Arg.Is<FulfillmentTarget>(t =>
                t.MediaType == MediaType.MusicAlbum
                && t.MusicBrainzReleaseGroupId == Discovery
                && t.MusicBrainzArtistId == Artist
                && t.ArtistName == "Daft Punk"),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Create_ShouldRefuseAnAlbumTheServerHas()
    {
        _bed.AddMusicAlbum(Discovery, "Discovery", Artist);
        _bed.AddCatalogAlbum("Discovery", Discovery);
        await _bed.SaveAsync();

        var act = () => _create.Handle(new CreateMediaRequestCommand(MediaType.MusicAlbum, Discovery), CancellationToken.None);

        (await act.Should().ThrowAsync<UnprocessableEntityException>())
            .WithMessage(CreateMediaRequestCommandHandler.AlreadyInCatalog);
    }

    [Test]
    public async Task Create_ShouldTurnAnArtistIntoOneRequestPerMissingRelease_OfTheKindsAskedFor()
    {
        _bed.SetRole(Roles.Administrator);
        var lidarr = AddLidarr();
        AddDiscography();

        // The server has the artist and one of its albums: the artist can still be asked for.
        var artistId = _bed.Catalog.AddArtist("Daft Punk");
        _bed.Catalog.AddExternalId(artistId, DiscoveryTestBed.MusicProviderName, Artist);
        _bed.AddCatalogAlbum("Homework", Homework, artistId);
        await _bed.SaveAsync();

        var dto = await _create.Handle(
            new CreateMediaRequestCommand(
                MediaType.MusicArtist,
                Artist,
                new MediaRequestOptions { ReleaseKinds = [MusicReleaseKinds.Ep, MusicReleaseKinds.Album] }),
            CancellationToken.None);
        await _bed.HandOverAsync();

        dto.Status.Should().Be(MediaRequestStatus.Approved);
        dto.ReleaseKinds.Should().Equal(MusicReleaseKinds.Album, MusicReleaseKinds.Ep);
        dto.AlbumCount.Should().Be(2);
        dto.AvailableAlbumCount.Should().Be(0);

        var parent = await _bed.Context.MediaRequests.SingleAsync(r => r.MediaType == MediaType.MusicArtist);
        var children = await _bed.Context.MediaRequests.Where(r => r.ParentRequestId == parent.Id).ToListAsync();
        children.Select(c => c.ExternalId).Should().BeEquivalentTo(
            [Discovery, Musique], "the album of the catalog, the single, the live album and the announced album are left out");
        children.Should().OnlyContain(c =>
            c.Status == MediaRequestStatus.Approved
            && c.Subtitle == "Daft Punk"
            && c.ArtistExternalId == Artist
            && c.FulfillerReference == "77"
            && !c.FromFollow
            && c.UserId == _bed.UserId);
        await lidarr.Received(2).SubmitAsync(Arg.Any<FulfillmentTarget>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Create_ShouldAskForAlbumsOnly_WhenNoKindIsNamed()
    {
        _bed.SetRole(Roles.Administrator);
        AddDiscography();

        var dto = await _create.Handle(new CreateMediaRequestCommand(MediaType.MusicArtist, Artist), CancellationToken.None);

        dto.ReleaseKinds.Should().Equal(MusicReleaseKinds.Album);
        dto.AlbumCount.Should().Be(2);
    }

    [Test]
    public async Task Create_ShouldCloseAnArtistRequestAtOnce_WhenTheServerHasEverythingAskedFor()
    {
        _bed.SetRole(Roles.Administrator);
        AddDiscography();
        _bed.AddCatalogAlbum("Discovery", Discovery);
        _bed.AddCatalogAlbum("Homework", Homework);
        await _bed.SaveAsync();

        var dto = await _create.Handle(new CreateMediaRequestCommand(MediaType.MusicArtist, Artist), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Available);
        (await _bed.Context.MediaRequests.CountAsync()).Should().Be(1);
    }

    [Test]
    public async Task Create_ShouldNotAskTwiceForAnAlbumSomeoneAlreadyAskedFor()
    {
        _bed.SetRole(Roles.Administrator);
        AddDiscography();
        _bed.AddRequest(MediaType.MusicAlbum, Discovery, MediaRequestStatus.Pending, _bed.Catalog.AddOtherUser());
        await _bed.SaveAsync();

        await _create.Handle(new CreateMediaRequestCommand(MediaType.MusicArtist, Artist), CancellationToken.None);

        (await _bed.Context.MediaRequests.CountAsync(r => r.ExternalId == Discovery)).Should().Be(1);
        (await _bed.Context.MediaRequests.CountAsync(r => r.ParentRequestId != null)).Should().Be(1);
    }

    [Test]
    public async Task Create_ShouldKeepAnArtistRequestAsFailed_WhenItsReleasesCannotBeListed()
    {
        _bed.SetRole(Roles.Administrator);
        _bed.AddMusicArtist(Artist, "Daft Punk");
        _bed.MusicProvider.GetArtistReleasesAsync(Artist, Arg.Any<CancellationToken>())
            .Returns<Task<IReadOnlyList<ExternalTitle>>>(_ => throw new HttpRequestException("musicbrainz is down"));

        var dto = await _create.Handle(new CreateMediaRequestCommand(MediaType.MusicArtist, Artist), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Failed);
        dto.FailureReason.Should().Be("musicbrainz is down");
    }

    [Test]
    public async Task Create_ShouldWaitForAnAdministrator_WhenNewReleasesAreToBeFollowed_EvenWithAutomaticApproval()
    {
        _bed.Settings = _bed.Settings with { DefaultRequestRights = new() { AutoApproval = [.. MediaRequestRights.AutoApproval] } };
        AddDiscography();

        var dto = await _create.Handle(
            new CreateMediaRequestCommand(MediaType.MusicArtist, Artist, new MediaRequestOptions { FollowNewReleases = true }),
            CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Pending);
        dto.FollowNewReleases.Should().BeTrue();
        (await _bed.Context.MediaRequests.CountAsync()).Should().Be(1);
    }

    [TestCase(MediaRequestStatus.Approved, false, false)]
    [TestCase(MediaRequestStatus.Available, true, false)]
    [TestCase(MediaRequestStatus.Available, false, true)]
    [TestCase(MediaRequestStatus.Declined, false, true)]
    public async Task Create_ShouldRefuseAnArtist_WhileItsRequestIsOpenOrFollowed(
        MediaRequestStatus existing, bool followed, bool accepted)
    {
        _bed.SetRole(Roles.Administrator);
        AddDiscography();
        _bed.AddRequest(MediaType.MusicArtist, Artist, existing).FollowNewReleases = followed;
        await _bed.SaveAsync();

        var act = () => _create.Handle(new CreateMediaRequestCommand(MediaType.MusicArtist, Artist), CancellationToken.None);

        if (accepted)
            await act.Should().NotThrowAsync();
        else
            (await act.Should().ThrowAsync<UnprocessableEntityException>()).WithMessage(CreateMediaRequestCommandHandler.AlreadyRequested);
    }

    [Test]
    public async Task Quota_ShouldCountAnArtistOnItsOwn_AndNotTheAlbumsItBrought()
    {
        _bed.Settings = _bed.Settings with { MusicQuotaLimit = 3, MusicQuotaDays = 7, ArtistQuotaLimit = 2, MovieQuotaLimit = 5 };
        var parent = _bed.AddRequest(MediaType.MusicArtist, Artist, MediaRequestStatus.Approved);
        AddChild(parent, Discovery);
        AddChild(parent, Homework);
        _bed.AddRequest(MediaType.MusicAlbum, Alive);
        _bed.AddRequest(MediaType.Movie, "10");
        await _bed.SaveAsync();
        var access = await _bed.Access.GetAsync();

        (await _bed.Quota.GetRemainingAsync(_bed.UserId, MediaType.MusicAlbum, access)).Should().Be(2, "one album asked on its own, the two an artist brought aside");
        (await _bed.Quota.GetRemainingAsync(_bed.UserId, MediaType.MusicArtist, access)).Should().Be(1);
        (await _bed.Quota.GetRemainingAsync(_bed.UserId, MediaType.Movie, access)).Should().Be(4);
    }

    [Test]
    public async Task Availability_ShouldCloseAnArtistRequest_WhenItsFirstAlbumArrives()
    {
        var parent = _bed.AddRequest(MediaType.MusicArtist, Artist, MediaRequestStatus.Approved);
        var arrived = AddChild(parent, Discovery);
        var waiting = AddChild(parent, Homework);
        _bed.AddCatalogAlbum("Discovery", Discovery);
        await _bed.SaveAsync();

        var count = (await _bed.Availability.CloseArrivedAsync()).Count;

        count.Should().Be(2);
        arrived.Status.Should().Be(MediaRequestStatus.Available);
        parent.Status.Should().Be(MediaRequestStatus.Available);
        waiting.Status.Should().Be(MediaRequestStatus.Approved);
    }

    [Test]
    public async Task Availability_ShouldNotCloseAnArtistRequest_BecauseTheServerHasTheArtist()
    {
        var parent = _bed.AddRequest(MediaType.MusicArtist, Artist, MediaRequestStatus.Approved);
        AddChild(parent, Discovery);
        var artistId = _bed.Catalog.AddArtist("Daft Punk");
        _bed.Catalog.AddExternalId(artistId, DiscoveryTestBed.MusicProviderName, Artist);
        _bed.AddCatalogAlbum("Homework", Homework, artistId);
        await _bed.SaveAsync();

        var count = (await _bed.Availability.CloseArrivedAsync()).Count;

        count.Should().Be(0);
        parent.Status.Should().Be(MediaRequestStatus.Approved);
    }

    [Test]
    public async Task AddNewReleases_ShouldAskForWhatCameOutSinceTheDate_OfTheKindsOfTheRequest()
    {
        var lidarr = AddLidarr();
        _bed.AddMusicArtist(Artist, "Daft Punk");
        _bed.SetReleases(
            Artist,
            _bed.AddMusicAlbum(Discovery, "Discovery", Artist),
            _bed.AddMusicAlbum(Homework, "Fresh", Artist, releaseDate: new DateOnly(2026, 5, 20)),
            _bed.AddMusicAlbum(OneMoreTime, "Fresh single", Artist, kind: MusicReleaseKinds.Single, releaseDate: new DateOnly(2026, 5, 21)),
            _bed.AddMusicAlbum(Upcoming, "Next", Artist, releaseDate: new DateOnly(2026, 7, 1)));
        var parent = _bed.AddRequest(MediaType.MusicArtist, Artist, MediaRequestStatus.Available);
        parent.Title = "Daft Punk";
        parent.FollowNewReleases = true;
        parent.ReleaseKinds = MusicReleaseKinds.Album;
        parent.RequestedAt = _bed.Time.GetUtcNow().AddDays(-40);
        await _bed.SaveAsync();

        var added = await _bed.Processor.AddNewReleasesAsync(parent, new DateOnly(2026, 5, 1));
        await _bed.SaveAsync();
        await _bed.HandOverAsync();

        added.Select(r => r.ExternalId).Should().Equal(Homework);
        added[0].FromFollow.Should().BeTrue();
        added[0].ParentRequestId.Should().Be(parent.Id);
        added[0].RequestedAt.Should().Be(_bed.Time.GetUtcNow());
        added[0].Subtitle.Should().Be("Daft Punk");
        await lidarr.Received(1).SubmitAsync(
            Arg.Is<FulfillmentTarget>(t => t.MusicBrainzReleaseGroupId == Homework), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task GetMine_ShouldListAnArtistRequestOnce_WithHowManyOfItsAlbumsArrived()
    {
        var parent = _bed.AddRequest(MediaType.MusicArtist, Artist, MediaRequestStatus.Available);
        AddChild(parent, Discovery, MediaRequestStatus.Available);
        AddChild(parent, Homework);
        await _bed.SaveAsync();
        var handler = new GetMyMediaRequestsQueryHandler(_bed.Context, _bed.CurrentUser, _bed.States, _bed.SettingsService, _bed.Names);

        var requests = await handler.Handle(new GetMyMediaRequestsQuery(), CancellationToken.None);

        var request = requests.Should().ContainSingle().Subject;
        request.MediaType.Should().Be(MediaType.MusicArtist);
        request.AlbumCount.Should().Be(2);
        request.AvailableAlbumCount.Should().Be(1);
    }

    [Test]
    public async Task GetExternalTitle_ShouldListWhatAnArtistReleased_WithWhatTheServerKnowsOfEachRelease()
    {
        AddDiscography();
        var parent = _bed.AddRequest(MediaType.MusicArtist, Artist, MediaRequestStatus.Approved);
        AddChild(parent, Discovery);
        var homeworkId = _bed.AddCatalogAlbum("Homework", Homework);
        await _bed.SaveAsync();
        var handler = new GetExternalTitleQueryHandler(
            _bed.Context, _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.Music, _bed.States, _bed.Quota, _bed.Policy, _bed.SerieOptions, _bed.Progress, _bed.Destinations, _bed.Names);

        var title = await handler.Handle(new GetExternalTitleQuery(MediaType.MusicArtist, Artist), CancellationToken.None);

        title.Title.Should().Be("Daft Punk");
        title.Releases.Should().HaveCount(6);
        title.Releases.Single(r => r.ExternalId == Discovery).RequestStatus.Should().Be(MediaRequestStatus.Approved);
        title.Releases.Single(r => r.ExternalId == Homework).CatalogMediaId.Should().Be(homeworkId);
        title.Releases.Single(r => r.ExternalId == Musique).ReleaseKind.Should().Be(MusicReleaseKinds.Ep);
        title.Request!.AlbumCount.Should().Be(1);
        title.CanRequest.Should().BeFalse("the request is still open");
    }

    [Test]
    public async Task GetExternalTitle_ShouldDescribeAnAlbumWithItsTracksAndItsArtist()
    {
        _bed.AddMusicAlbum(Discovery, "Discovery", Artist);
        var handler = new GetExternalTitleQueryHandler(
            _bed.Context, _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.Music, _bed.States, _bed.Quota, _bed.Policy, _bed.SerieOptions, _bed.Progress, _bed.Destinations, _bed.Names);

        var title = await handler.Handle(new GetExternalTitleQuery(MediaType.MusicAlbum, Discovery), CancellationToken.None);

        title.Subtitle.Should().Be("Daft Punk");
        title.ArtistExternalId.Should().Be(Artist);
        title.ReleaseKind.Should().Be(MusicReleaseKinds.Album);
        title.Tracks.Should().ContainSingle().Which.DurationSeconds.Should().Be(61);
        title.CanRequest.Should().BeTrue();
    }

    [Test]
    public async Task GetExternalTitle_ShouldNotFindMusic_WhenTheIdentifierIsNotOneOfTheProvider()
    {
        var handler = new GetExternalTitleQueryHandler(
            _bed.Context, _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.Music, _bed.States, _bed.Quota, _bed.Policy, _bed.SerieOptions, _bed.Progress, _bed.Destinations, _bed.Names);

        var act = () => handler.Handle(new GetExternalTitleQuery(MediaType.MusicAlbum, "603"), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
        await _bed.MusicProvider.DidNotReceive().GetDetailsAsync(Arg.Any<MediaType>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Search_ShouldAskTheMusicProvider_WhenMusicIsSearched()
    {
        var artist = _bed.AddMusicArtist(Artist, "Daft Punk");
        var album = _bed.AddMusicAlbum(Discovery, "Discovery", Artist);
        _bed.MusicProvider.SearchAsync("daft", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ExternalTitle>>([artist, album]));
        var handler = new SearchExternalTitlesQueryHandler(_bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.Music, _bed.Identifiers, _bed.States);

        var results = await handler.Handle(new SearchExternalTitlesQuery(" daft ", Music: true), CancellationToken.None);

        results.Select(r => r.MediaType).Should().Equal(MediaType.MusicArtist, MediaType.MusicAlbum);
        results[1].Subtitle.Should().Be("Daft Punk");
        results[1].ArtistExternalId.Should().Be(Artist);
        await _bed.Provider.DidNotReceive().SearchAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }
}
