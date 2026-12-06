using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Common.Settings;
using K7.Server.Application.Features.LinkPreview.Queries.GetLinkPreview;
using K7.Server.Application.Features.MediaShares.Services;
using K7.Server.Application.Features.Retrospectives.Commands.OpenRetrospectiveLink;
using K7.Server.Application.Features.Retrospectives.Commands.RegenerateRetrospectiveLink;
using K7.Server.Application.Features.Retrospectives.Services;
using K7.Server.Domain.Entities.Retrospectives;
using K7.Shared.Dtos;
using K7.Shared.Enums;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.UnitTests.Features.Retrospectives;

[TestFixture]
public class RetrospectiveSharingTests
{
    private const string Token = "a-public-link-token";

    private RetrospectiveTestBed _bed = null!;
    private IRetrospectivePolicy _policy = null!;
    private RetrospectiveLink _link = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new RetrospectiveTestBed();
        _bed.AddPlay(_bed.AddTrack("Song"), new DateTime(2025, 3, 1, 10, 0, 0));

        _policy = Substitute.For<IRetrospectivePolicy>();
        _policy.ArePublicLinksEnabledAsync(Arg.Any<CancellationToken>()).Returns(true);
        _policy.HasRetrospectiveAsync(_bed.UserId, Arg.Any<CancellationToken>()).Returns(true);
        _policy.RequireActorAsync(Arg.Any<CancellationToken>()).Returns(new RetrospectiveActor(_bed.UserId, false));

        _link = new RetrospectiveLink
        {
            Id = Guid.NewGuid(),
            UserId = _bed.UserId,
            TokenHash = ShareTokenHelper.Hash(Token),
            PeriodFrom = new DateOnly(2025, 1, 1),
            PeriodTo = new DateOnly(2025, 12, 31),
            TimeZoneId = "UTC"
        };
        _bed.Context.RetrospectiveLinks.Add(_link);
        _bed.Context.SaveChanges();
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public async Task Regenerate_ShouldCloseTheOldAddress_AndOpenTheNewOne()
    {
        var regenerate = new RegenerateRetrospectiveLinkCommandHandler(_bed.Context, _policy);
        var open = new OpenRetrospectiveLinkCommandHandler(_bed.Context, _policy, _bed.Builder, _bed.Time);

        var created = await regenerate.Handle(new RegenerateRetrospectiveLinkCommand(_link.Id), CancellationToken.None);

        created.Id.Should().Be(_link.Id);
        created.Token.Should().NotBe(Token);
        (await open.Handle(new OpenRetrospectiveLinkCommand(created.Token), CancellationToken.None)).TotalPlays.Should().Be(1);
        var old = () => open.Handle(new OpenRetrospectiveLinkCommand(Token), CancellationToken.None);
        await old.Should().ThrowAsync<Ardalis.GuardClauses.NotFoundException>();
    }

    [Test]
    public async Task Regenerate_ShouldRefuseALinkOfSomeoneElse()
    {
        _policy.RequireActorAsync(Arg.Any<CancellationToken>()).Returns(new RetrospectiveActor(_bed.AddUser("other"), false));
        var regenerate = new RegenerateRetrospectiveLinkCommandHandler(_bed.Context, _policy);

        var act = () => regenerate.Handle(new RegenerateRetrospectiveLinkCommand(_link.Id), CancellationToken.None);

        await act.Should().ThrowAsync<Ardalis.GuardClauses.NotFoundException>();
    }

    [Test]
    public async Task Regenerate_ShouldRefuseARevokedLink()
    {
        _link.RevokedAt = _bed.Time.Now;
        await _bed.Context.SaveChangesAsync();
        var regenerate = new RegenerateRetrospectiveLinkCommandHandler(_bed.Context, _policy);

        var act = () => regenerate.Handle(new RegenerateRetrospectiveLinkCommand(_link.Id), CancellationToken.None);

        await act.Should().ThrowAsync<UnprocessableEntityException>();
        (await _bed.Context.RetrospectiveLinks.AsNoTracking().SingleAsync()).TokenHash.Should().Be(ShareTokenHelper.Hash(Token));
    }

    [Test]
    public async Task LinkPreview_ShouldNameTheOwnerAndTheYear_AndNothingElse()
    {
        var preview = await PreviewAsync($"/retrospective/{_link.Id}");

        preview!.Retrospective.Should().Be(new RetrospectiveLinkPreview("owner", 2025, _link.PeriodFrom, _link.PeriodTo));
        preview.Title.Should().BeEmpty();
        preview.Description.Should().BeNull();
        preview.PictureId.Should().BeNull();
    }

    [Test]
    public async Task LinkPreview_ShouldBeEmpty_WhenTheLinkNoLongerOpens()
    {
        _link.RevokedAt = _bed.Time.Now;
        await _bed.Context.SaveChangesAsync();

        (await PreviewAsync($"/retrospective/{_link.Id}")).Should().BeNull();
    }

    [Test]
    public async Task LinkPreview_ShouldBeEmpty_WhenShareLinkPreviewsAreOff()
    {
        (await PreviewAsync($"/retrospective/{_link.Id}", new ServerFeatureFlagsDto { ShareLinkPreviewsEnabled = false }))
            .Should().BeNull();
    }

    [Test]
    public void Route_ShouldOnlyReadARetrospectiveLinkId()
    {
        LinkPreviewRoute.TryParse($"/retrospective/{_link.Id}", out var target).Should().BeTrue();
        target.Kind.Should().Be(LinkPreviewKind.Retrospective);
        target.Id.Should().Be(_link.Id);

        LinkPreviewRoute.TryParse("/retrospective", out _).Should().BeFalse();
        LinkPreviewRoute.TryParse("/retrospective/not-an-id", out _).Should().BeFalse();
    }

    private Task<K7.Server.Application.Features.LinkPreview.Queries.GetLinkPreview.LinkPreview?> PreviewAsync(string path, ServerFeatureFlagsDto? flags = null)
    {
        var settings = Substitute.For<IServerSettingsService>();
        settings.GetAsync(ApplicationSettingKeys.FeatureFlags, Arg.Any<CancellationToken>())
            .Returns(flags ?? new ServerFeatureFlagsDto());
        var handler = new GetLinkPreviewQueryHandler(
            _bed.Context,
            Substitute.For<IMediaShareManager>(),
            settings,
            _policy,
            _bed.Time);

        return handler.Handle(new GetLinkPreviewQuery(path), CancellationToken.None);
    }
}

[TestFixture]
public class RetrospectivePersonalityResolverTests
{
    private static List<int> Hours(params (int Hour, int Plays)[] plays)
    {
        var hours = Enumerable.Repeat(0, 24).ToList();
        foreach (var (hour, count) in plays)
            hours[hour] = count;
        return hours;
    }

    private static RetrospectiveDto Dto(
        int plays = 100,
        List<int>? hours = null,
        RetrospectiveMusicDto? music = null,
        RetrospectiveVideoDto? video = null,
        int activeDays = 50) => new()
        {
            TotalPlays = plays,
            ActiveDays = activeDays,
            PlaysByHour = hours ?? Hours((14, plays)),
            Music = music,
            Video = video
        };

    [Test]
    public void Resolve_ShouldSayNothing_WhenTooLittleWasPlayed() =>
        RetrospectivePersonalityResolver.Resolve(Dto(plays: 5)).Should().BeNull();

    [Test]
    public void Resolve_ShouldSeeANightOwl_WhenAThirdOfThePlaysAreAtNight() =>
        RetrospectivePersonalityResolver.Resolve(Dto(hours: Hours((23, 30), (2, 10), (14, 60))))
            .Should().Be(RetrospectivePersonality.NightOwl);

    [Test]
    public void Resolve_ShouldSeeAnEarlyBird_WhenAThirdOfThePlaysAreInTheMorning() =>
        RetrospectivePersonalityResolver.Resolve(Dto(hours: Hours((6, 40), (14, 60))))
            .Should().Be(RetrospectivePersonality.EarlyBird);

    [Test]
    public void Resolve_ShouldSeeAMarathoner_WhenSixEpisodesWereWatchedInADay()
    {
        var video = new RetrospectiveVideoDto
        {
            Episodes = 20,
            BiggestBinge = new RetrospectiveBingeDto { Serie = new RetrospectiveItemDto { Name = "Show" }, Episodes = 6 }
        };

        RetrospectivePersonalityResolver.Resolve(Dto(video: video)).Should().Be(RetrospectivePersonality.Marathoner);
    }

    [Test]
    public void Resolve_ShouldTellAnExplorerFromALoyalist()
    {
        var explorer = new RetrospectiveMusicDto { Plays = 100, UniqueTracks = 80, DiscoveredTracks = 60, Hours = 5 };
        var loyalist = new RetrospectiveMusicDto { Plays = 100, UniqueTracks = 10, DiscoveredTracks = 1, Hours = 5 };

        RetrospectivePersonalityResolver.Resolve(Dto(music: explorer)).Should().Be(RetrospectivePersonality.Explorer);
        RetrospectivePersonalityResolver.Resolve(Dto(music: loyalist)).Should().Be(RetrospectivePersonality.Loyalist);
    }

    [Test]
    public void Resolve_ShouldTellVideoHabitsApart()
    {
        RetrospectivePersonalityResolver.Resolve(Dto(video: new RetrospectiveVideoDto { SharedPercent = 60, Movies = 5 }))
            .Should().Be(RetrospectivePersonality.Social);
        RetrospectivePersonalityResolver.Resolve(Dto(video: new RetrospectiveVideoDto { Movies = 30, Episodes = 40 }))
            .Should().Be(RetrospectivePersonality.Cinephile);
        RetrospectivePersonalityResolver.Resolve(Dto(video: new RetrospectiveVideoDto { Movies = 3, Episodes = 150 }))
            .Should().Be(RetrospectivePersonality.SeriesFan);
    }

    [Test]
    public void Resolve_ShouldFallBackToMusicLoverRegularThenEclectic()
    {
        var music = new RetrospectiveMusicDto { Plays = 100, UniqueTracks = 40, Hours = 30 };

        RetrospectivePersonalityResolver.Resolve(Dto(music: music, video: new RetrospectiveVideoDto { Hours = 5 }))
            .Should().Be(RetrospectivePersonality.MusicLover);
        RetrospectivePersonalityResolver.Resolve(Dto(activeDays: 250, video: new RetrospectiveVideoDto { Hours = 5, Movies = 4 }))
            .Should().Be(RetrospectivePersonality.Regular);
        RetrospectivePersonalityResolver.Resolve(Dto(video: new RetrospectiveVideoDto { Hours = 5, Movies = 4 }))
            .Should().Be(RetrospectivePersonality.Eclectic);
    }
}
