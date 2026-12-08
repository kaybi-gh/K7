using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Events;

namespace K7.Server.Application.UnitTests.Features.MediaRequests;

[TestFixture]
public class MediaRequestSubmitterTests
{
    private const string Artist = "056e4f3e-d505-4dad-8ec1-d04f521cbb56";
    private const string Discovery = "00054665-89fb-3cdb-8f1c-f8d1c3f7a5a1";
    private const string Homework = "11154665-89fb-3cdb-8f1c-f8d1c3f7a5a1";

    private DiscoveryTestBed _bed = null!;

    [SetUp]
    public void SetUp() => _bed = new DiscoveryTestBed();

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private IMediaRequestFulfiller AddFulfiller(string name, params MediaType[] mediaTypes)
    {
        var fulfiller = Substitute.For<IMediaRequestFulfiller>();
        fulfiller.Name.Returns(name);
        fulfiller.Supports(Arg.Any<MediaType>()).Returns(call => mediaTypes.Contains(call.Arg<MediaType>()));
        fulfiller.SubmitAsync(Arg.Any<FulfillmentTarget>(), Arg.Any<CancellationToken>()).Returns("77");
        _bed.Fulfillers.Add(fulfiller);
        return fulfiller;
    }

    private MediaRequest AddAlbumOfAnArtist(string externalId, MediaRequest parent)
    {
        var album = _bed.AddRequest(MediaType.MusicAlbum, externalId, MediaRequestStatus.Approved);
        album.ParentRequestId = parent.Id;
        album.ArtistExternalId = Artist;
        album.DecidedAt = _bed.Time.GetUtcNow();
        return album;
    }

    [Test]
    public async Task SubmitWaitingAsync_ShouldHandOverTheAlbumsOfAnArtist_AndNeverTheArtist()
    {
        var lidarr = AddFulfiller("lidarr", MediaType.MusicAlbum, MediaType.MusicArtist);
        var parent = _bed.AddRequest(MediaType.MusicArtist, Artist, MediaRequestStatus.Approved);
        var first = AddAlbumOfAnArtist(Discovery, parent);
        var second = AddAlbumOfAnArtist(Homework, parent);
        await _bed.SaveAsync();

        var count = await _bed.HandOverAsync();

        count.Should().Be(2);
        first.FulfillerReference.Should().Be("77");
        second.FulfillerName.Should().Be("lidarr");
        parent.FulfillerReference.Should().BeNull();
        await lidarr.Received(2).SubmitAsync(Arg.Any<FulfillmentTarget>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task SubmitWaitingAsync_ShouldNotTellAServiceTwice()
    {
        var lidarr = AddFulfiller("lidarr", MediaType.MusicAlbum);
        var parent = _bed.AddRequest(MediaType.MusicArtist, Artist, MediaRequestStatus.Approved);
        AddAlbumOfAnArtist(Discovery, parent);
        await _bed.SaveAsync();

        await _bed.HandOverAsync();
        var again = await _bed.HandOverAsync();

        again.Should().Be(0);
        await lidarr.Received(1).SubmitAsync(Arg.Any<FulfillmentTarget>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task SubmitWaitingAsync_ShouldLeaveTheRequestApproved_WhenNoServiceTakesItsKindOfTitle()
    {
        var parent = _bed.AddRequest(MediaType.MusicArtist, Artist, MediaRequestStatus.Approved);
        var album = AddAlbumOfAnArtist(Discovery, parent);
        await _bed.SaveAsync();

        var count = await _bed.HandOverAsync();

        count.Should().Be(0);
        album.Status.Should().Be(MediaRequestStatus.Approved);
    }

    [Test]
    public async Task SubmitWaitingAsync_ShouldHandOverWhatWasAccepted_BeforeAServiceWasSetUp()
    {
        var parent = _bed.AddRequest(MediaType.MusicArtist, Artist, MediaRequestStatus.Approved);
        var album = AddAlbumOfAnArtist(Discovery, parent);
        await _bed.SaveAsync();
        await _bed.HandOverAsync();
        AddFulfiller("lidarr", MediaType.MusicAlbum);

        var count = await _bed.HandOverAsync();

        count.Should().Be(1);
        album.FulfillerReference.Should().Be("77");
    }

    [Test]
    public async Task SubmitWaitingAsync_ShouldLeaveATitleJustAccepted_ToWhoeverAcceptedIt()
    {
        var radarr = AddFulfiller("radarr", MediaType.Movie);
        var movie = _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Approved);
        movie.DecidedAt = _bed.Time.GetUtcNow();
        await _bed.SaveAsync();

        var count = await _bed.HandOverAsync();

        count.Should().Be(0);
        await radarr.DidNotReceive().SubmitAsync(Arg.Any<FulfillmentTarget>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task SubmitWaitingAsync_ShouldHandOverATitle_WhenItsHandOverWasCutShort()
    {
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        AddFulfiller("radarr", MediaType.Movie);
        var movie = _bed.AddRequest(MediaType.Movie, "10", MediaRequestStatus.Approved);
        movie.DecidedAt = _bed.Time.GetUtcNow() - MediaRequestSubmitter.HandOverGrace - TimeSpan.FromSeconds(1);
        await _bed.SaveAsync();

        var count = await _bed.HandOverAsync();

        count.Should().Be(1);
        movie.FulfillerReference.Should().Be("77");
    }

    [Test]
    public async Task SubmitWaitingAsync_ShouldGoOnWithTheOthers_AndTellTheRules_WhenAServiceRefusesAnAlbumOfAFollow()
    {
        var lidarr = AddFulfiller("lidarr", MediaType.MusicAlbum);
        lidarr.SubmitAsync(Arg.Is<FulfillmentTarget>(t => t.MusicBrainzReleaseGroupId == Discovery), Arg.Any<CancellationToken>())
            .Returns<string>(_ => throw new HttpRequestException("Lidarr HTTP 400"));
        var parent = _bed.AddRequest(MediaType.MusicArtist, Artist, MediaRequestStatus.Available);
        var refused = AddAlbumOfAnArtist(Discovery, parent);
        refused.FromFollow = true;
        refused.RequestedAt = _bed.Time.GetUtcNow().AddMinutes(-1);
        var taken = AddAlbumOfAnArtist(Homework, parent);
        await _bed.SaveAsync();
        var published = Substitute.For<IDomainEventPublisher>();

        var count = await _bed.HandOverAsync(published);

        count.Should().Be(2);
        refused.Status.Should().Be(MediaRequestStatus.Failed);
        refused.FailureReason.Should().Be("Lidarr HTTP 400");
        taken.FulfillerReference.Should().Be("77");
        await published.Received(1).PublishAsync(
            Arg.Is<MediaRequestFailedEvent>(e => e.RequestId == refused.Id), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task SubmitWaitingAsync_ShouldTellTheRequesterOnlyAboutWhatAServiceRefused()
    {
        var lidarr = AddFulfiller("lidarr", MediaType.MusicAlbum);
        lidarr.SubmitAsync(Arg.Is<FulfillmentTarget>(t => t.MusicBrainzReleaseGroupId == Discovery), Arg.Any<CancellationToken>())
            .Returns<string>(_ => throw new HttpRequestException("Lidarr HTTP 400"));
        var parent = _bed.AddRequest(MediaType.MusicArtist, Artist, MediaRequestStatus.Approved);
        AddAlbumOfAnArtist(Discovery, parent);
        AddAlbumOfAnArtist(Homework, parent);
        await _bed.SaveAsync();

        await _bed.HandOverAsync();

        await _bed.Notifier.Received(1).NotifyMediaRequestUpdatedAsync(
            "ident", MediaType.MusicAlbum, Discovery, MediaRequestStatus.Failed, Arg.Any<CancellationToken>());
        _bed.Notifier.ReceivedCalls().Should().ContainSingle("an album its service took says nothing: its state did not change");
    }

    [Test]
    public async Task SubmitWaitingAsync_ShouldKeepWhatItHandedOver_WhenTheRequesterCannotBeTold()
    {
        var lidarr = AddFulfiller("lidarr", MediaType.MusicAlbum);
        lidarr.SubmitAsync(Arg.Is<FulfillmentTarget>(t => t.MusicBrainzReleaseGroupId == Discovery), Arg.Any<CancellationToken>())
            .Returns<string>(_ => throw new HttpRequestException("Lidarr HTTP 400"));
        _bed.Notifier.NotifyMediaRequestUpdatedAsync(
                Arg.Any<string>(), Arg.Any<MediaType>(), Arg.Any<string>(), Arg.Any<MediaRequestStatus>(), Arg.Any<CancellationToken>())
            .Returns<Task>(_ => throw new InvalidOperationException("hub is down"));
        var parent = _bed.AddRequest(MediaType.MusicArtist, Artist, MediaRequestStatus.Approved);
        var refused = AddAlbumOfAnArtist(Discovery, parent);
        refused.RequestedAt = _bed.Time.GetUtcNow().AddMinutes(-1);
        var taken = AddAlbumOfAnArtist(Homework, parent);
        await _bed.SaveAsync();

        var count = await _bed.HandOverAsync();

        count.Should().Be(2);
        refused.Status.Should().Be(MediaRequestStatus.Failed);
        taken.FulfillerReference.Should().Be("77");
    }

    [Test]
    public async Task SubmitWaitingAsync_ShouldLeaveARefusedRequestAlone()
    {
        // Handing a refused album over again is the work of the daily check of the follows,
        // inside its retry window: the sweep only takes what no service heard about.
        var lidarr = AddFulfiller("lidarr", MediaType.MusicAlbum);
        var parent = _bed.AddRequest(MediaType.MusicArtist, Artist, MediaRequestStatus.Approved);
        var refused = AddAlbumOfAnArtist(Discovery, parent);
        refused.Status = MediaRequestStatus.Failed;
        refused.FailureReason = "Lidarr HTTP 400";
        await _bed.SaveAsync();

        var count = await _bed.HandOverAsync();

        count.Should().Be(0);
        refused.Status.Should().Be(MediaRequestStatus.Failed);
        await lidarr.DidNotReceive().SubmitAsync(Arg.Any<FulfillmentTarget>(), Arg.Any<CancellationToken>());
    }
}
