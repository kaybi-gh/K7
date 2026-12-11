using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.MediaRequests.Commands.ApproveMediaRequest;
using K7.Server.Application.Features.MediaRequests.Commands.CreateMediaRequest;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Features.MediaRequests;

/// <summary>
/// What an accepted artist request asks for (the back catalogue or not, and how much of it),
/// and who hears that the state of a request changed.
/// </summary>
[TestFixture]
public class MediaRequestProcessorTests
{
    private const string Artist = "056e4f3e-d505-4dad-8ec1-d04f521cbb56";
    private const string Discovery = "48117b90-a16e-34ca-a514-19c702df1158";
    private const string Homework = "00054665-89fb-3cdb-8f1c-f8d1c3f7a5a1";
    private const string Fresh = "5a3ad4d2-9fa4-3e0d-8c1a-000000000003";

    private DiscoveryTestBed _bed = null!;
    private MediaRequestEventPublisher _events = null!;
    private CreateMediaRequestCommandHandler _create = null!;
    private ArtistFollowService _follows = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new DiscoveryTestBed();
        _events = new MediaRequestEventPublisher(
            _bed.Names,
            Substitute.For<IDomainEventPublisher>(),
            NullLogger<MediaRequestEventPublisher>.Instance);
        _create = new CreateMediaRequestCommandHandler(
            _bed.Context, _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.States, _bed.Quota, _bed.Policy, _bed.Seasons, _bed.SerieFollows, _bed.Processor, _bed.Gate, _bed.Submissions, _events, _bed.Destinations, _bed.SettingsService, _bed.Time, _bed.Names);
        _follows = new ArtistFollowService(
            _bed.Context, _bed.Processor, _bed.Access, _bed.Policy, _bed.Gate, _bed.Submissions, _events, _bed.Time, NullLogger<ArtistFollowService>.Instance);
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

    /// <summary>An artist with two albums that are out for years.</summary>
    private void AddBackCatalog()
    {
        _bed.AddMusicArtist(Artist, "Daft Punk");
        _bed.SetReleases(
            Artist,
            _bed.AddMusicAlbum(Discovery, "Discovery", Artist),
            _bed.AddMusicAlbum(Homework, "Homework", Artist));
    }

    /// <summary>Adds to what the artist released an album out the day before today.</summary>
    private void ReleaseFreshAlbum()
    {
        var today = DateOnly.FromDateTime(_bed.Time.GetUtcNow().UtcDateTime);
        _bed.SetReleases(
            Artist,
            _bed.AddMusicAlbum(Discovery, "Discovery", Artist),
            _bed.AddMusicAlbum(Homework, "Homework", Artist),
            _bed.AddMusicAlbum(Fresh, "Fresh", Artist, releaseDate: today.AddDays(-1)));
    }

    private static MediaRequestOptions FollowOnly(bool follow = true, bool skipBackCatalog = true) =>
        new() { FollowNewReleases = follow, SkipBackCatalog = skipBackCatalog };

    private Task<List<MediaRequest>> AlbumsAsync() =>
        _bed.Context.MediaRequests.Where(r => r.MediaType == MediaType.MusicAlbum).ToListAsync();

    [Test]
    public async Task Create_ShouldCloseTheArtistRequestWithoutAskingForAnyAlbum_WhenTheBackCatalogIsSkipped()
    {
        _bed.SetRole(Roles.Administrator);
        var lidarr = AddLidarr();
        AddBackCatalog();

        var dto = await _create.Handle(
            new CreateMediaRequestCommand(MediaType.MusicArtist, Artist, FollowOnly()), CancellationToken.None);
        await _bed.HandOverAsync();

        dto.Status.Should().Be(MediaRequestStatus.Available);
        dto.FollowNewReleases.Should().BeTrue();
        dto.SkipBackCatalog.Should().BeTrue();
        dto.AlbumCount.Should().Be(0);
        var request = await _bed.Context.MediaRequests.SingleAsync();
        request.MediaType.Should().Be(MediaType.MusicArtist);
        request.AvailableAt.Should().Be(_bed.Time.GetUtcNow());
        request.FulfillerName.Should().Be("lidarr");
        await _bed.MusicProvider.DidNotReceive().GetArtistReleasesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        await lidarr.DidNotReceive().SubmitAsync(Arg.Any<FulfillmentTarget>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Check_ShouldAskOnlyForWhatCameOutAfterTheRequest_WhenTheBackCatalogWasSkipped()
    {
        _bed.SetRole(Roles.Administrator);
        var lidarr = AddLidarr();
        AddBackCatalog();
        await _create.Handle(
            new CreateMediaRequestCommand(MediaType.MusicArtist, Artist, FollowOnly()), CancellationToken.None);
        _bed.Time.Advance(TimeSpan.FromDays(3));
        ReleaseFreshAlbum();

        var count = await _follows.CheckAsync();
        await _bed.HandOverAsync();

        count.Should().Be(1);
        var album = (await AlbumsAsync()).Should().ContainSingle().Subject;
        album.ExternalId.Should().Be(Fresh);
        album.FromFollow.Should().BeTrue();
        album.FulfillerReference.Should().Be("77");
        await lidarr.Received(1).SubmitAsync(
            Arg.Is<FulfillmentTarget>(t => t.MusicBrainzReleaseGroupId == Fresh), Arg.Any<CancellationToken>());
        await lidarr.DidNotReceive().SubmitAsync(
            Arg.Is<FulfillmentTarget>(t => t.MusicBrainzReleaseGroupId == Discovery || t.MusicBrainzReleaseGroupId == Homework),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Create_ShouldAskForTheBackCatalog_WhenItIsSkippedWithoutFollowingTheArtist()
    {
        _bed.SetRole(Roles.Administrator);
        AddLidarr();
        AddBackCatalog();

        var dto = await _create.Handle(
            new CreateMediaRequestCommand(MediaType.MusicArtist, Artist, FollowOnly(follow: false)), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Approved);
        dto.SkipBackCatalog.Should().BeFalse("skipping the back catalogue means something only with the follow");
        (await AlbumsAsync()).Select(a => a.ExternalId).Should().BeEquivalentTo([Discovery, Homework]);
    }

    [Test]
    public async Task Create_ShouldAskForTheBackCatalog_WhenTheArtistIsFollowedWithoutSkippingIt()
    {
        _bed.SetRole(Roles.Administrator);
        AddLidarr();
        AddBackCatalog();

        var dto = await _create.Handle(
            new CreateMediaRequestCommand(MediaType.MusicArtist, Artist, FollowOnly(skipBackCatalog: false)), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Approved);
        dto.FollowNewReleases.Should().BeTrue();
        (await AlbumsAsync()).Select(a => a.ExternalId).Should().BeEquivalentTo([Discovery, Homework]);
    }

    [Test]
    public async Task Approve_ShouldCloseTheArtistRequestWithoutAskingForAnyAlbum_WhenTheRequesterSkippedTheBackCatalog()
    {
        AddLidarr();
        AddBackCatalog();
        var created = await _create.Handle(
            new CreateMediaRequestCommand(MediaType.MusicArtist, Artist, FollowOnly()), CancellationToken.None);
        _bed.SetRole(Roles.Administrator);
        var approve = new ApproveMediaRequestCommandHandler(
            _bed.Context, _bed.CurrentUser, _bed.Processor, _bed.Gate, _bed.Submissions, _events, _bed.Destinations, _bed.SettingsService, _bed.Names);

        var dto = await approve.Handle(new ApproveMediaRequestCommand(created.Id), CancellationToken.None);

        created.Status.Should().Be(MediaRequestStatus.Pending, "a follow always waits for an administrator");
        created.SkipBackCatalog.Should().BeTrue();
        dto.Status.Should().Be(MediaRequestStatus.Available);
        (await AlbumsAsync()).Should().BeEmpty();
        await _bed.Notifier.Received(1).NotifyMediaRequestUpdatedAsync(
            "ident", MediaType.MusicArtist, Artist, MediaRequestStatus.Available, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ApproveAsync_ShouldAskForTheBackCatalog_WhenTheFollowWasStoppedSinceItWasSkipped()
    {
        AddBackCatalog();
        var request = _bed.AddRequest(MediaType.MusicArtist, Artist);
        request.ReleaseKinds = MusicReleaseKinds.Album;
        request.FollowNewReleases = false;
        request.SkipBackCatalog = true;
        await _bed.SaveAsync();

        await _bed.Processor.ApproveAsync(request, _bed.UserId);
        await _bed.SaveAsync();

        request.Status.Should().Be(MediaRequestStatus.Approved);
        (await AlbumsAsync()).Select(a => a.ExternalId).Should().BeEquivalentTo([Discovery, Homework]);
    }

    [Test]
    public async Task ApproveAsync_ShouldAskForNoMoreAlbumsThanTheCap_WhenTheArtistReleasedMore()
    {
        var releases = ManyAlbums(MediaRequestProcessor.MaxArtistAlbums + 5);
        _bed.SetReleases(Artist, releases);
        var request = _bed.AddRequest(MediaType.MusicArtist, Artist);
        request.ReleaseKinds = MusicReleaseKinds.Album;
        await _bed.SaveAsync();

        await _bed.Processor.ApproveAsync(request, _bed.UserId);
        await _bed.SaveAsync();

        var albums = await AlbumsAsync();
        albums.Should().HaveCount(MediaRequestProcessor.MaxArtistAlbums);
        albums.Select(a => a.ExternalId).Should().BeEquivalentTo(
            releases.Take(MediaRequestProcessor.MaxArtistAlbums).Select(r => r.ExternalId),
            "the first ones the provider lists are the ones asked for");
        albums.Should().OnlyContain(a => a.ParentRequestId == request.Id && a.Status == MediaRequestStatus.Approved);
    }

    [Test]
    public async Task ApproveAsync_ShouldCountOnlyTheReleasesAskedFor_InTheCap()
    {
        // The singles come first in the list and are not asked for: they take no room.
        var singles = ManyAlbums(10, MusicReleaseKinds.Single, prefix: "single");
        var albums = ManyAlbums(MediaRequestProcessor.MaxArtistAlbums);
        _bed.SetReleases(Artist, [.. singles, .. albums]);
        var request = _bed.AddRequest(MediaType.MusicArtist, Artist);
        request.ReleaseKinds = MusicReleaseKinds.Album;
        await _bed.SaveAsync();

        await _bed.Processor.ApproveAsync(request, _bed.UserId);
        await _bed.SaveAsync();

        var asked = await AlbumsAsync();
        asked.Should().HaveCount(MediaRequestProcessor.MaxArtistAlbums);
        asked.Should().OnlyContain(a => a.ReleaseKind == MusicReleaseKinds.Album);
    }

    [Test]
    public async Task ApproveAsync_ShouldAskForEveryAlbum_WhenTheArtistReleasedExactlyTheCap()
    {
        _bed.SetReleases(Artist, ManyAlbums(MediaRequestProcessor.MaxArtistAlbums));
        var request = _bed.AddRequest(MediaType.MusicArtist, Artist);
        request.ReleaseKinds = MusicReleaseKinds.Album;
        await _bed.SaveAsync();

        await _bed.Processor.ApproveAsync(request, _bed.UserId);
        await _bed.SaveAsync();

        (await AlbumsAsync()).Should().HaveCount(MediaRequestProcessor.MaxArtistAlbums);
    }

    [Test]
    public async Task AddNewReleasesAsync_ShouldAskForNoMoreAlbumsThanTheCap_WhenAFollowedArtistReleasedMore()
    {
        var today = DateOnly.FromDateTime(_bed.Time.GetUtcNow().UtcDateTime);
        _bed.SetReleases(Artist, ManyAlbums(MediaRequestProcessor.MaxArtistAlbums + 5, releaseDate: today.AddDays(-1)));
        var follow = _bed.AddRequest(MediaType.MusicArtist, Artist, MediaRequestStatus.Available);
        follow.ReleaseKinds = MusicReleaseKinds.Album;
        follow.FollowNewReleases = true;
        await _bed.SaveAsync();

        var added = await _bed.Processor.AddNewReleasesAsync(follow, today.AddDays(-10));

        added.Should().HaveCount(MediaRequestProcessor.MaxArtistAlbums);
        added.Should().OnlyContain(a => a.FromFollow);
    }

    [TestCase(MediaRequestStatus.Pending)]
    [TestCase(MediaRequestStatus.Approved)]
    [TestCase(MediaRequestStatus.Declined)]
    [TestCase(MediaRequestStatus.Failed)]
    [TestCase(MediaRequestStatus.Available)]
    public async Task NotifyAsync_ShouldTellTheRequesterAndNobodyElse_WhateverTheStatus(MediaRequestStatus status)
    {
        var requester = _bed.Catalog.AddOtherUser();
        var request = _bed.AddRequest(MediaType.Movie, "10", status, requester);
        await _bed.SaveAsync();

        await _bed.Processor.NotifyAsync(request);

        await _bed.Notifier.Received(1).NotifyMediaRequestUpdatedAsync(
            $"ident-{requester}", MediaType.Movie, "10", status, Arg.Any<CancellationToken>());
        _bed.Notifier.ReceivedCalls().Should().ContainSingle("the administrator who decided is not told, only the requester");
    }

    [Test]
    public async Task NotifyAsync_ShouldTellNobody_WhenTheRequesterHasNoAccountToSignInWith()
    {
        var requester = _bed.Catalog.AddOtherUser();
        await _bed.SaveAsync();
        (await _bed.Context.Users.SingleAsync(u => u.Id == requester)).IdentityUserId = null;
        var request = _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Approved, requester);
        await _bed.SaveAsync();

        await _bed.Processor.NotifyAsync(request);

        _bed.Notifier.ReceivedCalls().Should().BeEmpty();
    }

    [Test]
    public async Task NotifyAsync_ShouldNotThrow_WhenTheRequesterCannotBeTold()
    {
        var request = _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Approved);
        await _bed.SaveAsync();
        NotifierFails(new InvalidOperationException("hub is down"));

        var act = () => _bed.Processor.NotifyAsync(request);

        await act.Should().NotThrowAsync();
        request.Status.Should().Be(MediaRequestStatus.Approved);
    }

    [Test]
    public async Task NotifyAsync_ShouldLetACancellationThrough()
    {
        var request = _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Approved);
        await _bed.SaveAsync();
        NotifierFails(new OperationCanceledException());

        var act = () => _bed.Processor.NotifyAsync(request);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Test]
    public async Task Approve_ShouldStillAcceptAndHandOverTheRequest_WhenTheRequesterCannotBeTold()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        var radarr = Substitute.For<IMediaRequestFulfiller>();
        radarr.Name.Returns("radarr");
        radarr.Supports(MediaType.Movie).Returns(true);
        radarr.SubmitAsync(Arg.Any<FulfillmentTarget>(), Arg.Any<CancellationToken>()).Returns("42");
        _bed.Fulfillers.Add(radarr);
        var request = _bed.AddRequest(MediaType.Movie, "10", userId: _bed.Catalog.AddOtherUser());
        await _bed.SaveAsync();
        _bed.SetRole(Roles.Administrator);
        NotifierFails(new InvalidOperationException("hub is down"));
        var approve = new ApproveMediaRequestCommandHandler(
            _bed.Context, _bed.CurrentUser, _bed.Processor, _bed.Gate, _bed.Submissions, _events, _bed.Destinations, _bed.SettingsService, _bed.Names);

        var dto = await approve.Handle(new ApproveMediaRequestCommand(request.Id), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Approved);
        var saved = await _bed.Context.MediaRequests.AsNoTracking().SingleAsync(r => r.Id == request.Id);
        saved.Status.Should().Be(MediaRequestStatus.Approved);
        saved.FulfillerReference.Should().Be("42");
    }

    private void NotifierFails(Exception exception) =>
        _bed.Notifier.NotifyMediaRequestUpdatedAsync(
                Arg.Any<string>(), Arg.Any<MediaType>(), Arg.Any<string>(), Arg.Any<MediaRequestStatus>(), Arg.Any<CancellationToken>())
            .Returns<Task>(_ => throw exception);

    private static ExternalTitle[] ManyAlbums(
        int count, string kind = MusicReleaseKinds.Album, string prefix = "album", DateOnly? releaseDate = null)
    {
        var released = releaseDate ?? new DateOnly(2020, 1, 1);
        return
        [
            .. Enumerable.Range(0, count).Select(index => new ExternalTitle(
                MediaType.MusicAlbum,
                $"{prefix}-{index:D4}",
                $"{prefix} {index}",
                released.Year,
                null,
                null,
                null,
                null,
                Subtitle: "Daft Punk",
                ReleaseKind: kind,
                ParentExternalId: Artist,
                ReleaseDate: released))
        ];
    }
}
