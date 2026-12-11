using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.Discovery.Queries.GetExternalTitle;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Features.MediaRequests.Commands.CreateMediaRequest;
using K7.Server.Application.Features.MediaRequests.Commands.JoinMediaRequest;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Features.MediaRequests;

/// <summary>The kinds of release an account may ask for (album, EP, single), at every way in.</summary>
[TestFixture]
public class MusicReleaseKindRightsTests
{
    private const string Artist = "056e4f3e-d505-4dad-8ec1-d04f521cbb56";
    private const string Discovery = "48117b90-a16e-34ca-a514-19c702df1158";
    private const string Musique = "5a3ad4d2-9fa4-3e0d-8c1a-000000000004";
    private const string OneMoreTime = "5a3ad4d2-9fa4-3e0d-8c1a-000000000005";
    private const string Alive = "5a3ad4d2-9fa4-3e0d-8c1a-000000000003";
    private const string FreshSingle = "5a3ad4d2-9fa4-3e0d-8c1a-000000000007";
    private const string FreshAlbum = "5a3ad4d2-9fa4-3e0d-8c1a-000000000008";

    private DiscoveryTestBed _bed = null!;
    private MediaRequestEventPublisher _events = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new DiscoveryTestBed();
        _events = new MediaRequestEventPublisher(_bed.Names, Substitute.For<IDomainEventPublisher>(), NullLogger<MediaRequestEventPublisher>.Instance);
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private CreateMediaRequestCommandHandler Create() =>
        new(_bed.Context, _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.States, _bed.Quota, _bed.Policy, _bed.Seasons, _bed.SerieFollows, _bed.Processor, _bed.Gate, _bed.Submissions, _events, _bed.Destinations, _bed.SettingsService, _bed.Time, _bed.Names);

    private JoinMediaRequestCommandHandler Join() =>
        new(_bed.Context, _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.Quota, _bed.Policy, new MediaRequestVoices(_bed.Context), _bed.Processor, _bed.Gate, _bed.Submissions, _events, _bed.Destinations, _bed.Time, _bed.Names);

    // With the offers read, as the pages get them: the cards of the releases say what they offer.
    private GetExternalTitleQueryHandler TitleHandler() =>
        new(_bed.Context, _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.Music,
            new ExternalTitleStateResolver(_bed.Context, new MediaAccessFilter(_bed.Context), _bed.Library, new MediaRequestOfferReader(_bed.Access, _bed.Policy, _bed.Quota)),
            _bed.Quota, _bed.Policy, _bed.SerieOptions, _bed.Progress, _bed.Destinations, _bed.Names);

    // Every music request, albums only.
    private Task AlbumsOnlyAsync(Guid? userId = null) =>
        _bed.Policy.SetAsync(userId ?? _bed.UserId, new UserMediaRequestPolicyDto
        {
            MusicRights = [.. MediaRequestRights.MusicRequests, MediaRequestRights.MusicKindAlbum]
        });

    private void AddDiscography()
    {
        _bed.AddMusicArtist(Artist, "Daft Punk");
        _bed.SetReleases(
            Artist,
            _bed.AddMusicAlbum(Discovery, "Discovery", Artist),
            _bed.AddMusicAlbum(Musique, "Musique Vol. 1", Artist, kind: MusicReleaseKinds.Ep),
            _bed.AddMusicAlbum(OneMoreTime, "One More Time", Artist, kind: MusicReleaseKinds.Single),
            _bed.AddMusicAlbum(Alive, "Alive 2007", Artist, kind: MusicReleaseKinds.Other));
    }

    [Test]
    public void ReleaseKindsOf_ShouldAllowEveryKind_WhenTheRightsNameNone()
    {
        MediaRequestRights.ReleaseKindsOf([MediaRequestRights.MusicAlbum]).Should().Equal(MusicReleaseKinds.Requestable);
        MediaRequestRights.ReleaseKindsOf([MediaRequestRights.MusicKindEp]).Should().Equal(MusicReleaseKinds.Ep);
        MediaRequestRights.AllowsReleaseKind([MediaRequestRights.MusicKindAlbum], MusicReleaseKinds.Other).Should().BeTrue("a live album goes with the albums");
        MediaRequestRights.AllowsReleaseKind([MediaRequestRights.MusicKindAlbum], MusicReleaseKinds.Single).Should().BeFalse();
        MediaRequestErrorCodes.NotAllowedFor(MediaRequestRights.MusicKindSingle).Should().Be(MediaRequestErrorCodes.NotAllowedReleaseKind);
    }

    [Test]
    public async Task Create_ShouldRefuseASingle_WhenTheAccountMayOnlyAskForAlbums()
    {
        AddDiscography();
        await AlbumsOnlyAsync();

        var act = () => Create().Handle(new CreateMediaRequestCommand(MediaType.MusicAlbum, OneMoreTime), CancellationToken.None);

        (await act.Should().ThrowAsync<UnprocessableEntityException>()).WithMessage(MediaRequestErrorCodes.NotAllowedReleaseKind);
    }

    [Test]
    public async Task Create_ShouldAcceptAnAlbumAndALiveAlbum_WhenTheAccountMayOnlyAskForAlbums()
    {
        AddDiscography();
        await AlbumsOnlyAsync();

        await Create().Handle(new CreateMediaRequestCommand(MediaType.MusicAlbum, Discovery), CancellationToken.None);
        await Create().Handle(new CreateMediaRequestCommand(MediaType.MusicAlbum, Alive), CancellationToken.None);

        (await _bed.Context.MediaRequests.CountAsync()).Should().Be(2);
    }

    [Test]
    public async Task Create_ShouldKeepOnlyTheAllowedKinds_OfAnArtist()
    {
        AddDiscography();
        await AlbumsOnlyAsync();

        var dto = await Create().Handle(
            new CreateMediaRequestCommand(MediaType.MusicArtist, Artist,
                new MediaRequestOptions { ReleaseKinds = [MusicReleaseKinds.Album, MusicReleaseKinds.Ep, MusicReleaseKinds.Single] }),
            CancellationToken.None);

        dto.ReleaseKinds.Should().Equal(MusicReleaseKinds.Album);
    }

    [Test]
    public async Task Create_ShouldRefuseAnArtist_WhenNoKindAskedIsAllowed()
    {
        AddDiscography();
        await AlbumsOnlyAsync();

        var act = () => Create().Handle(
            new CreateMediaRequestCommand(MediaType.MusicArtist, Artist, new MediaRequestOptions { ReleaseKinds = [MusicReleaseKinds.Single] }),
            CancellationToken.None);

        (await act.Should().ThrowAsync<UnprocessableEntityException>()).WithMessage(MediaRequestErrorCodes.NotAllowedReleaseKind);
    }

    [Test]
    public async Task Join_ShouldRefuseAVoiceForASingle_WhenTheAccountMayOnlyAskForAlbums()
    {
        AddDiscography();
        var request = _bed.AddRequest(MediaType.MusicAlbum, OneMoreTime, MediaRequestStatus.Pending, _bed.Catalog.AddOtherUser());
        request.ReleaseKind = MusicReleaseKinds.Single;
        await _bed.SaveAsync();
        await AlbumsOnlyAsync();

        var act = () => Join().Handle(new JoinMediaRequestCommand(request.Id), CancellationToken.None);

        (await act.Should().ThrowAsync<UnprocessableEntityException>()).WithMessage(MediaRequestErrorCodes.NotAllowedReleaseKind);
    }

    [Test]
    public async Task GetExternalTitle_ShouldOfferNoRequest_ForASingleOrItsCard_WhenTheAccountMayOnlyAskForAlbums()
    {
        AddDiscography();
        await AlbumsOnlyAsync();

        var single = await TitleHandler().Handle(new GetExternalTitleQuery(MediaType.MusicAlbum, OneMoreTime), CancellationToken.None);
        var artist = await TitleHandler().Handle(new GetExternalTitleQuery(MediaType.MusicArtist, Artist), CancellationToken.None);

        single.CanRequest.Should().BeFalse();
        artist.CanRequest.Should().BeTrue("the artist may still be asked with its albums");
        artist.Releases.Should().HaveCount(4, "the releases stay listed");
        artist.Releases.Single(r => r.ExternalId == OneMoreTime).RequestAction.Should().Be(ExternalTitleRequestAction.None);
        artist.Releases.Single(r => r.ExternalId == Musique).RequestAction.Should().Be(ExternalTitleRequestAction.None);
        artist.Releases.Single(r => r.ExternalId == Discovery).RequestAction.Should().Be(ExternalTitleRequestAction.Request);
        artist.Releases.Single(r => r.ExternalId == Alive).RequestAction.Should().Be(ExternalTitleRequestAction.Request);
    }

    [Test]
    public async Task Follow_ShouldBringOnlyTheKindsItsAuthorMayStillAskFor()
    {
        var today = DateOnly.FromDateTime(_bed.Time.GetUtcNow().UtcDateTime);
        _bed.AddMusicArtist(Artist, "Daft Punk");
        _bed.SetReleases(
            Artist,
            _bed.AddMusicAlbum(FreshAlbum, "Fresh", Artist, releaseDate: today.AddDays(-2)),
            _bed.AddMusicAlbum(FreshSingle, "Fresh single", Artist, kind: MusicReleaseKinds.Single, releaseDate: today.AddDays(-1)));
        var follow = _bed.AddRequest(MediaType.MusicArtist, Artist, MediaRequestStatus.Available);
        follow.Title = "Daft Punk";
        follow.FollowNewReleases = true;
        follow.ReleaseKinds = MusicReleaseKinds.Join([MusicReleaseKinds.Album, MusicReleaseKinds.Single]);
        follow.DecidedAt = _bed.Time.GetUtcNow().AddDays(-10);
        await _bed.SaveAsync();
        // Singles were allowed when the artist was followed, no longer.
        await AlbumsOnlyAsync();
        var service = new ArtistFollowService(
            _bed.Context, _bed.Processor, _bed.Access, _bed.Policy, _bed.Gate, _bed.Submissions, _events, _bed.Time, NullLogger<ArtistFollowService>.Instance);

        (await service.CheckAsync()).Should().Be(1);

        (await _bed.Context.MediaRequests.Where(r => r.MediaType == MediaType.MusicAlbum).Select(r => r.ExternalId).ToListAsync())
            .Should().Equal(FreshAlbum);
    }
}
