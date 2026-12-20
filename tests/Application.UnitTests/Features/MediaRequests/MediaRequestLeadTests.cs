using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.MediaRequests.Commands.DeleteMediaRequest;
using K7.Server.Application.Features.MetadataPictures.Services;
using K7.Server.Application.Features.Users.Commands.DeleteUser;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Features.MediaRequests;

/// <summary>The account leading a request goes away: the request stays for the other accounts waiting for it.</summary>
[TestFixture]
public class MediaRequestLeadTests
{
    private DiscoveryTestBed _bed = null!;
    private Guid _author;
    private Guid _second;
    private Guid _third;

    [SetUp]
    public void SetUp()
    {
        _bed = new DiscoveryTestBed();
        _author = _bed.Catalog.AddOtherUser();
        _second = _bed.Catalog.AddOtherUser();
        _third = _bed.Catalog.AddOtherUser();
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private Task DeleteAccountAsync(Guid userId) =>
        new DeleteUserCommandHandler(_bed.Context, Substitute.For<IIdentityService>(), Substitute.For<IUser>())
            .Handle(new DeleteUserCommand(userId), CancellationToken.None);

    private MediaRequest AddRequest(MediaType mediaType, MediaRequestStatus status, params Guid[] joiners)
    {
        var request = _bed.AddRequest(mediaType, "10", status, _author);
        request.AddRequester(_author, request.RequestedAt);
        var at = request.RequestedAt;
        foreach (var joiner in joiners)
            request.AddRequester(joiner, at = at.AddMinutes(1));
        return request;
    }

    private SerieFollow AddFollow(MediaRequest request, Guid userId)
    {
        var follow = new SerieFollow
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Kind = SerieFollowKind.Upcoming,
            ProviderName = "tmdb",
            ExternalId = "10",
            Title = "Glass Orchard",
            RequestId = request.Id
        };
        _bed.Context.SerieFollows.Add(follow);
        return follow;
    }

    [Test]
    public async Task DeletingTheAuthor_ShouldHandTheRequestToTheEarliestOtherAccount()
    {
        var request = AddRequest(MediaType.Movie, MediaRequestStatus.Pending, _second, _third);
        await _bed.SaveAsync();
        _bed.Context.ChangeTracker.Clear();

        await DeleteAccountAsync(_author);

        _bed.Context.ChangeTracker.Clear();
        var saved = await _bed.Context.MediaRequests.Include(r => r.Participants).SingleAsync(r => r.Id == request.Id);
        saved.UserId.Should().Be(_second);
        saved.Participants.Select(p => p.UserId).Should().BeEquivalentTo([_second, _third]);
    }

    [Test]
    public async Task DeletingTheAuthor_ShouldRemoveTheRequest_WhenNobodyElseWaits()
    {
        AddRequest(MediaType.Movie, MediaRequestStatus.Pending);
        await _bed.SaveAsync();
        _bed.Context.ChangeTracker.Clear();

        await DeleteAccountAsync(_author);

        (await _bed.Context.MediaRequests.CountAsync()).Should().Be(0);
    }

    [Test]
    public async Task DeletingTheAuthor_ShouldHandOverTheAlbumsOfAnArtist_AndTheFollowsOfASeries()
    {
        var artist = AddRequest(MediaType.MusicArtist, MediaRequestStatus.Approved, _second);
        var album = _bed.AddRequest(MediaType.MusicAlbum, "20", MediaRequestStatus.Approved, _author);
        album.ParentRequestId = artist.Id;
        var serie = _bed.AddRequest(MediaType.Serie, "30", MediaRequestStatus.Pending, _author);
        serie.AddRequester(_author, serie.RequestedAt);
        serie.AddRequester(_third, serie.RequestedAt.AddMinutes(1));
        var follow = AddFollow(serie, _author);
        await _bed.SaveAsync();
        _bed.Context.ChangeTracker.Clear();

        await DeleteAccountAsync(_author);

        _bed.Context.ChangeTracker.Clear();
        (await _bed.Context.MediaRequests.SingleAsync(r => r.Id == artist.Id)).UserId.Should().Be(_second);
        (await _bed.Context.MediaRequests.SingleAsync(r => r.Id == album.Id)).UserId.Should().Be(_second);
        (await _bed.Context.MediaRequests.SingleAsync(r => r.Id == serie.Id)).UserId.Should().Be(_third);
        (await _bed.Context.SerieFollows.SingleAsync(f => f.Id == follow.Id)).UserId.Should().Be(_third);
    }

    [Test]
    public async Task DeletingAJoiner_ShouldLeaveTheRequestToItsAuthor()
    {
        var request = AddRequest(MediaType.Movie, MediaRequestStatus.Pending, _second);
        await _bed.SaveAsync();
        _bed.Context.ChangeTracker.Clear();

        await DeleteAccountAsync(_second);

        _bed.Context.ChangeTracker.Clear();
        var saved = await _bed.Context.MediaRequests.Include(r => r.Participants).SingleAsync(r => r.Id == request.Id);
        saved.UserId.Should().Be(_author);
        saved.Participants.Select(p => p.UserId).Should().Equal(_author);
    }

    [Test]
    public async Task AuthorLeaving_ShouldHandTheFollowsItStartedToTheNextAccount()
    {
        var serie = _bed.AddRequest(MediaType.Serie, "30", MediaRequestStatus.Pending, _bed.UserId);
        serie.AddRequester(_bed.UserId, serie.RequestedAt);
        serie.AddRequester(_second, serie.RequestedAt.AddMinutes(1));
        var follow = AddFollow(serie, _bed.UserId);
        await _bed.SaveAsync();
        _bed.Context.ChangeTracker.Clear();

        await new DeleteMediaRequestCommandHandler(_bed.Context, _bed.CurrentUser, new MetadataPictureDeletionService(_bed.Context, NullLogger<MetadataPictureDeletionService>.Instance))
            .Handle(new DeleteMediaRequestCommand(serie.Id), CancellationToken.None);

        _bed.Context.ChangeTracker.Clear();
        (await _bed.Context.MediaRequests.SingleAsync(r => r.Id == serie.Id)).UserId.Should().Be(_second);
        (await _bed.Context.SerieFollows.SingleAsync(f => f.Id == follow.Id)).UserId.Should().Be(_second);
    }
}
