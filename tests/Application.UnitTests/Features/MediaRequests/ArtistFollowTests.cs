using Ardalis.GuardClauses;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Queries.GetExternalTitle;
using K7.Server.Application.Features.MediaRequests.Commands.UnfollowArtist;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Events;
using K7.Shared.Dtos.Discovery;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Features.MediaRequests;

/// <summary>Following what an artist releases: the daily check, and stopping the follow.</summary>
[TestFixture]
public class ArtistFollowTests
{
    private const string Artist = "056e4f3e-d505-4dad-8ec1-d04f521cbb56";
    private const string Other = "056e4f3e-d505-4dad-8ec1-d04f521cbb57";
    private const string Old = "48117b90-a16e-34ca-a514-19c702df1158";
    private const string Fresh = "00054665-89fb-3cdb-8f1c-f8d1c3f7a5a1";
    private const string OtherFresh = "5a3ad4d2-9fa4-3e0d-8c1a-000000000003";

    private DiscoveryTestBed _bed = null!;
    private IDomainEventPublisher _published = null!;
    private ArtistFollowService _service = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new DiscoveryTestBed();
        _published = Substitute.For<IDomainEventPublisher>();
        var events = new MediaRequestEventPublisher(
            _bed.Names,
            _published,
            NullLogger<MediaRequestEventPublisher>.Instance);
        _service = new ArtistFollowService(
            _bed.Context, _bed.Processor, _bed.Access, _bed.Policy, _bed.Gate, _bed.Submissions, events, _bed.Time, NullLogger<ArtistFollowService>.Instance);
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

    /// <summary>A request for an artist, accepted ten days ago.</summary>
    private MediaRequest AddFollow(
        string artistId = Artist, MediaRequestStatus status = MediaRequestStatus.Available, bool follow = true, Guid? userId = null)
    {
        var request = _bed.AddRequest(MediaType.MusicArtist, artistId, status, userId);
        request.Title = "Daft Punk";
        request.FollowNewReleases = follow;
        request.ReleaseKinds = MusicReleaseKinds.Album;
        request.RequestedAt = _bed.Time.GetUtcNow().AddDays(-12);
        request.DecidedAt = _bed.Time.GetUtcNow().AddDays(-10);
        return request;
    }

    /// <summary>One album out before the request was accepted, one out since.</summary>
    private void SetReleases(string artistId = Artist, string freshId = Fresh)
    {
        var today = DateOnly.FromDateTime(_bed.Time.GetUtcNow().UtcDateTime);
        _bed.SetReleases(
            artistId,
            _bed.AddMusicAlbum(Old, "Discovery", artistId),
            _bed.AddMusicAlbum(freshId, "Fresh", artistId, releaseDate: today.AddDays(-2)));
    }

    [Test]
    public async Task Check_ShouldAskForWhatCameOutSinceTheRequestWasAccepted_AndTellTheRules()
    {
        var lidarr = AddLidarr();
        var follow = AddFollow();
        SetReleases();
        await _bed.SaveAsync();

        var count = await _service.CheckAsync();
        await _bed.HandOverAsync();

        count.Should().Be(1);
        var album = await _bed.Context.MediaRequests.SingleAsync(r => r.MediaType == MediaType.MusicAlbum);
        album.ExternalId.Should().Be(Fresh);
        album.ParentRequestId.Should().Be(follow.Id);
        album.FromFollow.Should().BeTrue();
        album.Status.Should().Be(MediaRequestStatus.Approved);
        album.FulfillerReference.Should().Be("77");
        await lidarr.Received(1).SubmitAsync(
            Arg.Is<FulfillmentTarget>(t => t.MusicBrainzReleaseGroupId == Fresh), Arg.Any<CancellationToken>());
        await _published.Received(1).PublishAsync(
            Arg.Is<MediaRequestApprovedEvent>(e => e.ExternalId == Fresh && e.FromFollow && e.ArtistName == "Daft Punk"), Arg.Any<CancellationToken>());
        await _bed.Notifier.Received(1).NotifyMediaRequestUpdatedAsync(
            Arg.Any<string>(), MediaType.MusicAlbum, Fresh, MediaRequestStatus.Approved, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Check_ShouldAskOnlyOnce_WhenItRunsAgain()
    {
        AddLidarr();
        AddFollow();
        SetReleases();
        await _bed.SaveAsync();
        await _service.CheckAsync();

        var count = await _service.CheckAsync();

        count.Should().Be(0);
        (await _bed.Context.MediaRequests.CountAsync(r => r.MediaType == MediaType.MusicAlbum)).Should().Be(1);
    }

    [TestCase(MediaRequestStatus.Pending, true)]
    [TestCase(MediaRequestStatus.Declined, true)]
    [TestCase(MediaRequestStatus.Available, false)]
    public async Task Check_ShouldLeaveAnArtistAlone_WhenItIsNotFollowed(MediaRequestStatus status, bool follow)
    {
        AddLidarr();
        AddFollow(status: status, follow: follow);
        SetReleases();
        await _bed.SaveAsync();

        var count = await _service.CheckAsync();

        count.Should().Be(0);
        (await _bed.Context.MediaRequests.AnyAsync(r => r.MediaType == MediaType.MusicAlbum)).Should().BeFalse();
    }

    [Test]
    public async Task Check_ShouldGoOnWithTheOtherArtists_WhenOneCannotBeListed()
    {
        AddLidarr();
        AddFollow();
        AddFollow(Other).RequestedAt = _bed.Time.GetUtcNow().AddDays(-11);
        _bed.MusicProvider.GetArtistReleasesAsync(Artist, Arg.Any<CancellationToken>())
            .Returns<Task<IReadOnlyList<ExternalTitle>>>(_ => throw new HttpRequestException("down"));
        SetReleases(Other, OtherFresh);
        await _bed.SaveAsync();

        var count = await _service.CheckAsync();

        count.Should().Be(1);
        (await _bed.Context.MediaRequests.SingleAsync(r => r.MediaType == MediaType.MusicAlbum)).ExternalId.Should().Be(OtherFresh);
    }

    [Test]
    public async Task Check_ShouldHandOverAgainAnAlbumRefusedNotLongAgo()
    {
        var lidarr = AddLidarr();
        var recent = _bed.AddRequest(MediaType.MusicAlbum, Fresh, MediaRequestStatus.Failed);
        recent.DecidedAt = _bed.Time.GetUtcNow().AddHours(-20);
        recent.FailureReason = "artist not ready";
        var old = _bed.AddRequest(MediaType.MusicAlbum, Old, MediaRequestStatus.Failed);
        old.DecidedAt = _bed.Time.GetUtcNow().AddDays(-5);
        await _bed.SaveAsync();

        await _service.CheckAsync();

        recent.Status.Should().Be(MediaRequestStatus.Approved);
        recent.FailureReason.Should().BeNull();
        old.Status.Should().Be(MediaRequestStatus.Failed);
        await lidarr.Received(1).SubmitAsync(Arg.Any<FulfillmentTarget>(), Arg.Any<CancellationToken>());
    }

    [TestCase(0, true)]
    [TestCase(-1, true)]
    [TestCase(1, false)]
    public async Task Check_ShouldHandOverAgainARefusedAlbum_OnlyUntilTheEndOfTheRetryWindow(int secondsPastTheWindow, bool retried)
    {
        var lidarr = AddLidarr();
        var album = _bed.AddRequest(MediaType.MusicAlbum, Fresh, MediaRequestStatus.Failed);
        album.DecidedAt = _bed.Time.GetUtcNow() - ArtistFollowService.RetryWindow - TimeSpan.FromSeconds(secondsPastTheWindow);
        album.FailureReason = "artist not ready";
        await _bed.SaveAsync();

        await _service.CheckAsync();

        album.Status.Should().Be(retried ? MediaRequestStatus.Approved : MediaRequestStatus.Failed);
        album.FailureReason.Should().Be(retried ? null : "artist not ready");
        await lidarr.Received(retried ? 1 : 0).SubmitAsync(Arg.Any<FulfillmentTarget>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Check_ShouldHandOverARefusedAlbumAtEachCheck_AndGiveUpOnceTheRetryWindowIsOver()
    {
        var lidarr = AddLidarr();
        lidarr.SubmitAsync(Arg.Any<FulfillmentTarget>(), Arg.Any<CancellationToken>())
            .Returns<string>(_ => throw new HttpRequestException("Lidarr HTTP 400"));
        var album = _bed.AddRequest(MediaType.MusicAlbum, Fresh, MediaRequestStatus.Failed);
        album.DecidedAt = _bed.Time.GetUtcNow();
        album.FailureReason = "artist not ready";
        await _bed.SaveAsync();

        await _service.CheckAsync();
        _bed.Time.Advance(TimeSpan.FromHours(24));
        await _service.CheckAsync();

        album.Status.Should().Be(MediaRequestStatus.Failed);
        album.FailureReason.Should().Be("Lidarr HTTP 400");
        await lidarr.Received(2).SubmitAsync(Arg.Any<FulfillmentTarget>(), Arg.Any<CancellationToken>());

        _bed.Time.Advance(TimeSpan.FromHours(25));
        await _service.CheckAsync();

        album.Status.Should().Be(MediaRequestStatus.Failed);
        await lidarr.Received(2).SubmitAsync(Arg.Any<FulfillmentTarget>(), Arg.Any<CancellationToken>());
        await _bed.Notifier.DidNotReceive().NotifyMediaRequestUpdatedAsync(
            Arg.Any<string>(), Arg.Any<MediaType>(), Arg.Any<string>(), Arg.Any<MediaRequestStatus>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Check_ShouldTellTheRequester_WhenARefusedAlbumIsTakenAtLast()
    {
        AddLidarr();
        var album = _bed.AddRequest(MediaType.MusicAlbum, Fresh, MediaRequestStatus.Failed);
        album.DecidedAt = _bed.Time.GetUtcNow().AddHours(-1);
        album.FailureReason = "artist not ready";
        await _bed.SaveAsync();

        await _service.CheckAsync();

        album.FulfillerReference.Should().Be("77");
        await _bed.Notifier.Received(1).NotifyMediaRequestUpdatedAsync(
            "ident", MediaType.MusicAlbum, Fresh, MediaRequestStatus.Approved, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Check_ShouldLeaveARefusedAlbumAsItWas_WhenNoServiceTakesAlbumsAnyMore()
    {
        var album = _bed.AddRequest(MediaType.MusicAlbum, Fresh, MediaRequestStatus.Failed);
        album.DecidedAt = _bed.Time.GetUtcNow().AddHours(-1);
        album.FailureReason = "artist not ready";
        await _bed.SaveAsync();

        await _service.CheckAsync();

        album.Status.Should().Be(MediaRequestStatus.Failed);
        album.FailureReason.Should().Be("artist not ready");
        _bed.Notifier.ReceivedCalls().Should().BeEmpty();
    }

    [Test]
    public async Task Check_ShouldNotHandOverAgainARefusedMovie_HoweverRecent()
    {
        var radarr = Substitute.For<IMediaRequestFulfiller>();
        radarr.Name.Returns("radarr");
        radarr.Supports(MediaType.Movie).Returns(true);
        _bed.Fulfillers.Add(radarr);
        var movie = _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Failed);
        movie.DecidedAt = _bed.Time.GetUtcNow().AddHours(-1);
        await _bed.SaveAsync();

        await _service.CheckAsync();

        movie.Status.Should().Be(MediaRequestStatus.Failed);
        await radarr.DidNotReceive().SubmitAsync(Arg.Any<FulfillmentTarget>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Unfollow_ShouldStopTheFollow_AndKeepTheRequest()
    {
        AddLidarr();
        var follow = AddFollow();
        SetReleases();
        await _bed.SaveAsync();
        var handler = new UnfollowArtistCommandHandler(_bed.Context, _bed.CurrentUser);

        await handler.Handle(new UnfollowArtistCommand(follow.Id), CancellationToken.None);

        follow.FollowNewReleases.Should().BeFalse();
        follow.Status.Should().Be(MediaRequestStatus.Available);
        (await _service.CheckAsync()).Should().Be(0);
    }

    [Test]
    public async Task Unfollow_ShouldReadAsMissing_WhenTheRequestIsSomeoneElses()
    {
        var follow = AddFollow(userId: _bed.Catalog.AddOtherUser());
        await _bed.SaveAsync();
        var handler = new UnfollowArtistCommandHandler(_bed.Context, _bed.CurrentUser);

        var act = () => handler.Handle(new UnfollowArtistCommand(follow.Id), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
        follow.FollowNewReleases.Should().BeTrue();
    }

    [Test]
    public async Task Unfollow_ShouldBeOpenToAnAdministrator()
    {
        var follow = AddFollow(userId: _bed.Catalog.AddOtherUser());
        await _bed.SaveAsync();
        _bed.SetRole(Roles.Administrator);
        var handler = new UnfollowArtistCommandHandler(_bed.Context, _bed.CurrentUser);

        await handler.Handle(new UnfollowArtistCommand(follow.Id), CancellationToken.None);

        follow.FollowNewReleases.Should().BeFalse();
    }

    [Test]
    public async Task GetExternalTitle_ShouldSayTheFollowCanBeStopped_ToItsAuthor()
    {
        _bed.AddMusicArtist(Artist, "Daft Punk");
        SetReleases();
        AddFollow();
        await _bed.SaveAsync();
        var handler = new GetExternalTitleQueryHandler(
            _bed.Context, _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.Music, _bed.States, _bed.Quota, _bed.Policy, _bed.SerieOptions, _bed.Progress, _bed.Destinations, _bed.Names);

        var dto = await handler.Handle(new GetExternalTitleQuery(MediaType.MusicArtist, Artist), CancellationToken.None);

        dto.CanUnfollow.Should().BeTrue();
        dto.CanRequest.Should().BeFalse();
        dto.Request!.IsFollowing.Should().BeTrue();
    }

    [Test]
    public async Task Check_ShouldAskForNothing_WhenMusicCanNoLongerBeAskedFor()
    {
        AddLidarr();
        AddFollow();
        SetReleases();
        await _bed.SaveAsync();
        _bed.Settings = _bed.Settings with { MusicRequestsEnabled = false };

        var count = await _service.CheckAsync();

        count.Should().Be(0);
        (await _bed.Context.MediaRequests.CountAsync(r => r.MediaType == MediaType.MusicAlbum)).Should().Be(0);
    }

    [Test]
    public async Task Check_ShouldNotAskAgain_ForAnAlbumThatWasRefused()
    {
        AddLidarr();
        AddFollow();
        SetReleases();
        _bed.AddRequest(MediaType.MusicAlbum, Fresh, MediaRequestStatus.Declined);
        await _bed.SaveAsync();

        var count = await _service.CheckAsync();

        count.Should().Be(0, "what an administrator refused is not asked again behind their back");
    }
}
