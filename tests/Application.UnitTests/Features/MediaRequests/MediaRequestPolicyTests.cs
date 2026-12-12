using Ardalis.GuardClauses;
using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Commands.UpdateDiscoverySettings;
using K7.Server.Application.Features.Discovery.Queries.GetExternalTitle;
using K7.Server.Application.Features.MediaIssues.Services;
using K7.Server.Application.Features.MediaRequests.Commands.CreateMediaRequest;
using K7.Server.Application.Features.MediaRequests.Commands.UpdateUserMediaRequestPolicy;
using K7.Server.Application.Features.MediaRequests.Queries.GetAdminMediaRequests;
using K7.Server.Application.Features.MediaRequests.Queries.GetUserMediaRequestPolicy;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Settings;
using K7.Shared.Dtos.Discovery;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Features.MediaRequests;

/// <summary>The rights and the quotas an administrator sets for the server and for one account.</summary>
[TestFixture]
public class MediaRequestPolicyTests
{
    private const string Artist = "056e4f3e-d505-4dad-8ec1-d04f521cbb56";
    private const string Discovery = "48117b90-a16e-34ca-a514-19c702df1158";
    private const string Homework = "00054665-89fb-3cdb-8f1c-f8d1c3f7a5a1";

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

    private void AddDiscography()
    {
        _bed.AddMusicArtist(Artist, "Daft Punk");
        _bed.SetReleases(
            Artist,
            _bed.AddMusicAlbum(Discovery, "Discovery", Artist),
            _bed.AddMusicAlbum(Homework, "Homework", Artist));
    }

    private void SetDefaultRights(params string[] rights) =>
        _bed.Settings = _bed.Settings with { DefaultRequestRights = new MediaRequestRightsDto { Music = [.. rights] } };

    private Task SetOwnRightsAsync(params string[] rights) =>
        _bed.Policy.SetAsync(_bed.UserId, new UserMediaRequestPolicyDto { MusicRights = [.. rights] });

    private Task SetOwnQuotaAsync(string kind, MediaRequestQuotaMode mode, int limit = 1, int days = 7) =>
        _bed.Policy.SetAsync(_bed.UserId, new UserMediaRequestPolicyDto
        {
            Quotas = new Dictionary<string, MediaRequestQuotaOverrideDto>
            {
                [kind] = new() { Mode = mode, Limit = limit, Days = days }
            }
        });

    private GetExternalTitleQueryHandler TitleHandler() =>
        new(_bed.Context, _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.Music, _bed.States, _bed.Quota, _bed.Policy, _bed.SerieOptions, _bed.Progress, _bed.Destinations, _bed.Names);

    // ---- Rights: the rules -------------------------------------------------------------

    [Test]
    public void Required_ShouldAskTheAlbumRight_ForAnAlbum()
    {
        MediaRequestRights.Required(MediaType.MusicAlbum).Should().Equal(MediaRequestRights.MusicAlbum);
        MediaRequestRights.Required(MediaType.Movie).Should().Equal(MediaRequestRights.MovieRequest);
    }

    [Test]
    public void Required_ShouldAskTheDiscography_UnlessTheArtistIsOnlyFollowed()
    {
        MediaRequestRights.Required(MediaType.MusicArtist)
            .Should().Equal(MediaRequestRights.MusicDiscography);
        MediaRequestRights.Required(MediaType.MusicArtist, new MediaRequestOptions { FollowNewReleases = true })
            .Should().Equal(MediaRequestRights.MusicDiscography, MediaRequestRights.MusicFollow);
        MediaRequestRights.Required(MediaType.MusicArtist, new MediaRequestOptions { FollowNewReleases = true, SkipBackCatalog = true })
            .Should().Equal(MediaRequestRights.MusicFollow);
        MediaRequestRights.Required(MediaType.MusicArtist, new MediaRequestOptions { SkipBackCatalog = true })
            .Should().Equal([MediaRequestRights.MusicDiscography], "leaving the back catalog alone only means something when following");
    }

    [Test]
    public void AllowsAny_ShouldOfferTheArtistButton_WithTheDiscographyOrTheFollowRight()
    {
        MediaRequestRights.AllowsAny(MediaType.MusicArtist, [MediaRequestRights.MusicFollow]).Should().BeTrue();
        MediaRequestRights.AllowsAny(MediaType.MusicArtist, [MediaRequestRights.MusicDiscography]).Should().BeTrue();
        MediaRequestRights.AllowsAny(MediaType.MusicArtist, [MediaRequestRights.MusicAlbum]).Should().BeFalse();
        MediaRequestRights.AllowsAny(MediaType.MusicAlbum, []).Should().BeFalse();
        MediaRequestRights.AllowsAny(MediaType.Movie, []).Should().BeFalse();
        MediaRequestRights.AllowsAny(MediaType.Movie, [MediaRequestRights.MovieRequest]).Should().BeTrue();
    }

    [Test]
    public void MovieRight_ShouldBeGivenByDefault_AndBeTheOnlyRightOfItsFamily()
    {
        new MediaRequestRightsDto().Movies.Should().Equal(MediaRequestRights.MovieRequest);
        MediaRequestRights.FamilyOf(MediaType.Movie).Should().Equal(MediaRequestRights.MovieRequest);
        new UserMediaRequestPolicyDto().MovieRights.Should().BeNull("an account follows the server by default");
        new UserMediaRequestPolicyDto { MovieRights = [] }.IsDefault.Should().BeFalse();
    }

    [Test]
    public async Task Create_ShouldRefuseAMovie_WhenTheServerTakesTheMovieRightAway()
    {
        _bed.Settings = _bed.Settings with { DefaultRequestRights = new MediaRequestRightsDto { Movies = [] } };
        _bed.AddTitle(MediaType.Movie, "10", "Dune");

        var act = () => _create.Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None);

        (await act.Should().ThrowAsync<UnprocessableEntityException>())
            .WithMessage(CreateMediaRequestCommandHandler.NotAllowed);
        (await _bed.Context.MediaRequests.CountAsync()).Should().Be(0);
    }

    [Test]
    public async Task Create_ShouldRefuseAMovie_WhenTheAccountMayNotRequestMovies()
    {
        await _bed.Policy.SetAsync(_bed.UserId, new UserMediaRequestPolicyDto { MovieRights = [] });
        _bed.AddTitle(MediaType.Movie, "10", "Dune");

        var act = () => _create.Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None);

        (await act.Should().ThrowAsync<UnprocessableEntityException>())
            .WithMessage(CreateMediaRequestCommandHandler.NotAllowed);
    }

    [Test]
    public async Task Create_ShouldTakeAMovie_WhenTheAccountMayRequestMoviesUnlikeTheServer()
    {
        _bed.Settings = _bed.Settings with { DefaultRequestRights = new MediaRequestRightsDto { Movies = [] } };
        await _bed.Policy.SetAsync(_bed.UserId, new UserMediaRequestPolicyDto { MovieRights = [MediaRequestRights.MovieRequest] });
        _bed.AddTitle(MediaType.Movie, "10", "Dune");

        var dto = await _create.Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Pending);
    }

    [Test]
    public async Task Title_ShouldOfferNoRequest_WhenTheAccountMayNotRequestMovies()
    {
        await _bed.Policy.SetAsync(_bed.UserId, new UserMediaRequestPolicyDto { MovieRights = [] });
        _bed.AddTitle(MediaType.Movie, "10", "Dune");

        var title = await TitleHandler().Handle(new GetExternalTitleQuery(MediaType.Movie, "10"), CancellationToken.None);

        title.CanRequest.Should().BeFalse("the page hides its request button");
    }

    [Test]
    public void Normalize_ShouldDropUnknownAndRepeatedRights()
    {
        MediaRequestRights.Normalize(["music.album", "nope", "music.album", "music.follow"], MediaRequestRights.Music)
            .Should().BeEquivalentTo([MediaRequestRights.MusicAlbum, MediaRequestRights.MusicFollow]);
    }

    // ---- Rights: enforced on requests --------------------------------------------------

    [Test]
    public async Task Create_ShouldRefuseAnAlbum_WhenTheServerGivesNoAlbumRight()
    {
        SetDefaultRights(MediaRequestRights.MusicDiscography);
        _bed.AddMusicAlbum(Discovery, "Discovery", Artist);

        var act = () => _create.Handle(new CreateMediaRequestCommand(MediaType.MusicAlbum, Discovery), CancellationToken.None);

        (await act.Should().ThrowAsync<UnprocessableEntityException>())
            .WithMessage(CreateMediaRequestCommandHandler.NotAllowed);
        (await _bed.Context.MediaRequests.CountAsync()).Should().Be(0);
    }

    [Test]
    public async Task Create_ShouldRefuseAnAlbum_WhenTheAccountHasNoRightAtAll()
    {
        await SetOwnRightsAsync();
        _bed.AddMusicAlbum(Discovery, "Discovery", Artist);

        var act = () => _create.Handle(new CreateMediaRequestCommand(MediaType.MusicAlbum, Discovery), CancellationToken.None);

        (await act.Should().ThrowAsync<UnprocessableEntityException>())
            .WithMessage(CreateMediaRequestCommandHandler.NotAllowed);
    }

    [Test]
    public async Task Create_ShouldFollowTheRightsOfTheAccount_OverThoseOfTheServer()
    {
        SetDefaultRights();
        await SetOwnRightsAsync(MediaRequestRights.MusicAlbum);
        _bed.AddMusicAlbum(Discovery, "Discovery", Artist);

        var dto = await _create.Handle(new CreateMediaRequestCommand(MediaType.MusicAlbum, Discovery), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Pending);
    }

    [Test]
    public async Task Create_ShouldRefuseADiscography_WithTheFollowRightOnly()
    {
        SetDefaultRights(MediaRequestRights.MusicFollow);
        AddDiscography();

        var act = () => _create.Handle(new CreateMediaRequestCommand(MediaType.MusicArtist, Artist), CancellationToken.None);

        (await act.Should().ThrowAsync<UnprocessableEntityException>())
            .WithMessage(CreateMediaRequestCommandHandler.NotAllowed);
    }

    [Test]
    public async Task Create_ShouldFollowAnArtist_WithTheFollowRightOnly_WhenWhatIsOutIsLeftAlone()
    {
        SetDefaultRights(MediaRequestRights.MusicFollow);
        AddDiscography();

        var dto = await _create.Handle(
            new CreateMediaRequestCommand(
                MediaType.MusicArtist, Artist, new MediaRequestOptions { FollowNewReleases = true, SkipBackCatalog = true }),
            CancellationToken.None);

        dto.FollowNewReleases.Should().BeTrue();
    }

    [Test]
    public async Task Create_ShouldRefuseToFollow_WithoutTheFollowRight()
    {
        SetDefaultRights(MediaRequestRights.MusicDiscography, MediaRequestRights.MusicAlbum);
        AddDiscography();

        var act = () => _create.Handle(
            new CreateMediaRequestCommand(MediaType.MusicArtist, Artist, new MediaRequestOptions { FollowNewReleases = true }),
            CancellationToken.None);

        (await act.Should().ThrowAsync<UnprocessableEntityException>())
            .WithMessage(MediaRequestErrorCodes.NotAllowedFollow);
    }

    [Test]
    public async Task Create_ShouldNotLimitAnAdministrator()
    {
        _bed.SetRole(Roles.Administrator);
        SetDefaultRights();
        _bed.AddMusicAlbum(Discovery, "Discovery", Artist);

        var dto = await _create.Handle(new CreateMediaRequestCommand(MediaType.MusicAlbum, Discovery), CancellationToken.None);

        dto.Status.Should().Be(MediaRequestStatus.Approved);
    }

    [Test]
    public async Task Rights_ShouldBeEveryRightOfTheFamily_ForAnAdministrator()
    {
        _bed.SetRole(Roles.Administrator);
        SetDefaultRights();
        var access = await _bed.Access.GetAsync();

        (await _bed.Policy.GetRightsAsync(_bed.UserId, MediaType.MusicArtist, access))
            .Should().BeEquivalentTo(MediaRequestRights.Music);
    }

    [Test]
    public async Task Title_ShouldOfferNoRequest_WhenNoRightCoversTheArtist()
    {
        SetDefaultRights(MediaRequestRights.MusicAlbum);
        AddDiscography();

        var title = await TitleHandler().Handle(new GetExternalTitleQuery(MediaType.MusicArtist, Artist), CancellationToken.None);

        title.CanRequest.Should().BeFalse();
        title.RequestRights.Should().Equal(MediaRequestRights.MusicAlbum);
    }

    [Test]
    public async Task Title_ShouldTellTheRightsOfTheAccount()
    {
        await SetOwnRightsAsync(MediaRequestRights.MusicFollow);
        AddDiscography();

        var title = await TitleHandler().Handle(new GetExternalTitleQuery(MediaType.MusicArtist, Artist), CancellationToken.None);

        title.CanRequest.Should().BeTrue("following what comes next is still a request");
        title.RequestRights.Should().Equal(MediaRequestRights.MusicFollow);
    }

    // ---- Quotas of one account -----------------------------------------------------------

    [Test]
    public async Task Quota_ShouldFollowTheServer_WhenTheAccountHasNoOverride()
    {
        _bed.Settings = _bed.Settings with { MovieQuotaLimit = 3 };
        _bed.AddRequest(MediaType.Movie, "10");
        await _bed.SaveAsync();
        var access = await _bed.Access.GetAsync();

        (await _bed.Quota.GetRemainingAsync(_bed.UserId, MediaType.Movie, access)).Should().Be(2);
    }

    [Test]
    public async Task Quota_ShouldFollowItsOwnLimit_WhenTheAccountHasACustomOne()
    {
        _bed.Settings = _bed.Settings with { MovieQuotaLimit = 3 };
        await SetOwnQuotaAsync(MediaRequestQuotaKinds.Movie, MediaRequestQuotaMode.Custom, limit: 10, days: 30);
        _bed.AddRequest(MediaType.Movie, "10", requestedAt: _bed.Time.GetUtcNow().AddDays(-20));
        await _bed.SaveAsync();
        var access = await _bed.Access.GetAsync();

        (await _bed.Quota.GetRemainingAsync(_bed.UserId, MediaType.Movie, access)).Should().Be(9);
        (await _bed.Quota.GetRemainingAsync(_bed.UserId, MediaType.Serie, access)).Should().BeNull("only movies were changed");
    }

    [Test]
    public async Task Quota_ShouldLimitAnAccount_EvenWhenTheServerHasNoLimit()
    {
        await SetOwnQuotaAsync(MediaRequestQuotaKinds.Album, MediaRequestQuotaMode.Custom, limit: 1);
        _bed.AddRequest(MediaType.MusicAlbum, Discovery);
        await _bed.SaveAsync();
        var access = await _bed.Access.GetAsync();

        (await _bed.Quota.GetRemainingAsync(_bed.UserId, MediaType.MusicAlbum, access)).Should().Be(0);
    }

    [Test]
    public async Task Quota_ShouldBeLifted_WhenTheAccountIsUnlimited()
    {
        _bed.Settings = _bed.Settings with { MovieQuotaLimit = 1 };
        await SetOwnQuotaAsync(MediaRequestQuotaKinds.Movie, MediaRequestQuotaMode.Unlimited, days: 30);
        _bed.AddRequest(MediaType.Movie, "10");
        await _bed.SaveAsync();
        var access = await _bed.Access.GetAsync();

        (await _bed.Quota.GetRemainingAsync(_bed.UserId, MediaType.Movie, access)).Should().BeNull();
    }

    [Test]
    public async Task Create_ShouldRefuse_WhenTheCustomQuotaOfTheAccountIsReached()
    {
        await SetOwnQuotaAsync(MediaRequestQuotaKinds.Movie, MediaRequestQuotaMode.Custom, limit: 1);
        _bed.AddRequest(MediaType.Movie, "11");
        _bed.AddTitle(MediaType.Movie, "10", "Dune");
        await _bed.SaveAsync();

        var act = () => _create.Handle(new CreateMediaRequestCommand(MediaType.Movie, "10"), CancellationToken.None);

        (await act.Should().ThrowAsync<UnprocessableEntityException>())
            .WithMessage(CreateMediaRequestCommandHandler.QuotaExceeded);
    }

    // ---- Storage ---------------------------------------------------------------------------

    [Test]
    public async Task Set_ShouldRemoveThePolicy_WhenItFollowsTheServerInEverything()
    {
        await SetOwnRightsAsync(MediaRequestRights.MusicAlbum);

        await _bed.Policy.SetAsync(_bed.UserId, new UserMediaRequestPolicyDto
        {
            Quotas = new Dictionary<string, MediaRequestQuotaOverrideDto>
            {
                [MediaRequestQuotaKinds.Movie] = new() { Mode = MediaRequestQuotaMode.Server, Limit = 4 }
            }
        });

        (await _bed.UserSettings.GetAsync(_bed.UserId, UserSettingKeys.MediaRequestPolicy)).Should().BeNull();
        (await _bed.Policy.GetAsync(_bed.UserId)).IsDefault.Should().BeTrue();
    }

    [Test]
    public async Task Get_ShouldFollowTheServer_WhenTheStoredValueCannotBeRead()
    {
        await _bed.UserSettings.SetAsync(_bed.UserId, UserSettingKeys.MediaRequestPolicy, "{not json");

        (await _bed.Policy.GetAsync(_bed.UserId)).IsDefault.Should().BeTrue();
    }

    [Test]
    public void Normalize_ShouldKeepKnownKindsAndOverridesOnly()
    {
        var policy = MediaRequestPolicyService.Normalize(new UserMediaRequestPolicyDto
        {
            Quotas = new Dictionary<string, MediaRequestQuotaOverrideDto>
            {
                ["book"] = new() { Mode = MediaRequestQuotaMode.Custom },
                [MediaRequestQuotaKinds.Serie] = new() { Mode = MediaRequestQuotaMode.Server },
                [MediaRequestQuotaKinds.Artist] = new() { Mode = MediaRequestQuotaMode.Unlimited, Limit = 40, Days = 8 },
                [MediaRequestQuotaKinds.Album] = new() { Mode = MediaRequestQuotaMode.Unlimited, Days = 0 }
            },
            MusicRights = ["music.album", "nope"]
        });

        policy.Quotas.Keys.Should().BeEquivalentTo([MediaRequestQuotaKinds.Artist, MediaRequestQuotaKinds.Album]);
        policy.Quotas[MediaRequestQuotaKinds.Artist].Limit.Should().Be(1, "an unlimited quota keeps no limit");
        policy.Quotas[MediaRequestQuotaKinds.Artist].Days.Should().Be(8, "the period typed next to no limit reads back");
        policy.Quotas[MediaRequestQuotaKinds.Album].Days.Should().Be(7, "a period out of bounds becomes the default one");
        policy.MusicRights.Should().Equal(MediaRequestRights.MusicAlbum);
    }

    [Test]
    public async Task Get_ShouldGiveBackThePeriodOfAnUnlimitedQuota_AsSaved()
    {
        await SetOwnQuotaAsync(MediaRequestQuotaKinds.Movie, MediaRequestQuotaMode.Unlimited, limit: 0, days: 8);

        var policy = await _bed.Policy.GetAsync(_bed.UserId);

        policy.QuotaOf(MediaRequestQuotaKinds.Movie).Should().Be(
            new MediaRequestQuotaOverrideDto { Mode = MediaRequestQuotaMode.Unlimited, Days = 8 });
        policy.IsDefault.Should().BeFalse();
    }

    // ---- Administration of one account ------------------------------------------------------

    [Test]
    public async Task GetUserPolicy_ShouldDescribeTheAccountAndTheServer()
    {
        _bed.Settings = _bed.Settings with
        {
            MovieQuotaLimit = 2,
            MovieQuotaDays = 14,
            SerieDiscoverEnabled = false,
            DefaultRequestRights = new MediaRequestRightsDto { Music = [MediaRequestRights.MusicAlbum] }
        };
        await SetOwnQuotaAsync(MediaRequestQuotaKinds.Serie, MediaRequestQuotaMode.Unlimited);
        var parent = _bed.AddRequest(MediaType.MusicArtist, Artist);
        _bed.AddRequest(MediaType.MusicAlbum, Discovery).ParentRequestId = parent.Id;
        _bed.AddRequest(MediaType.Movie, "10");
        _bed.AddRequest(MediaType.Movie, "11", userId: _bed.Catalog.AddOtherUser());
        await _bed.SaveAsync();
        var handler = new GetUserMediaRequestPolicyQueryHandler(_bed.Context, _bed.SettingsService, _bed.Policy);

        var result = await handler.Handle(new GetUserMediaRequestPolicyQuery(_bed.UserId), CancellationToken.None);

        result.RequestsEnabled.Should().BeTrue();
        result.RequestCount.Should().Be(2, "the albums of an artist count as the artist");
        result.Policy.QuotaOf(MediaRequestQuotaKinds.Serie).Mode.Should().Be(MediaRequestQuotaMode.Unlimited);
        result.ServerQuotas[MediaRequestQuotaKinds.Movie].Should().Be(new MediaRequestQuotaDto { Limit = 2, Days = 14 });
        result.ServerQuotas.Keys.Should().BeEquivalentTo(MediaRequestQuotaKinds.All);
        result.DefaultRights.Music.Should().Equal(MediaRequestRights.MusicAlbum);
        result.SuggestedDiscoverRights.Should().Equal(
            [MediaRequestRights.MovieDiscover, MediaRequestRights.MusicDiscover], "only the kinds the server suggests can be given");
    }

    [Test]
    public async Task GetUserPolicy_ShouldNotFindAnUnknownAccount()
    {
        var handler = new GetUserMediaRequestPolicyQueryHandler(_bed.Context, _bed.SettingsService, _bed.Policy);

        var act = () => handler.Handle(new GetUserMediaRequestPolicyQuery(Guid.NewGuid()), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Test]
    public async Task UpdateUserPolicy_ShouldSaveThePolicyOfTheAccount()
    {
        var handler = new UpdateUserMediaRequestPolicyCommandHandler(_bed.Context, _bed.Policy);

        await handler.Handle(
            new UpdateUserMediaRequestPolicyCommand(_bed.UserId, new UserMediaRequestPolicyDto { MusicRights = [] }),
            CancellationToken.None);

        (await _bed.Policy.GetAsync(_bed.UserId)).MusicRights.Should().BeEmpty("an empty set means no music request");
    }

    [Test]
    public async Task UpdateUserPolicy_ShouldNotFindAnUnknownAccount()
    {
        var handler = new UpdateUserMediaRequestPolicyCommandHandler(_bed.Context, _bed.Policy);

        var act = () => handler.Handle(
            new UpdateUserMediaRequestPolicyCommand(Guid.NewGuid(), new UserMediaRequestPolicyDto()), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task AdminList_ShouldTellWhetherRequestsAreOn(bool enabled)
    {
        _bed.SetRole(Roles.Administrator);
        _bed.Settings = _bed.Settings with { RequestsEnabled = enabled };
        var handler = new GetAdminMediaRequestsQueryHandler(_bed.Context, _bed.CurrentUser, _bed.States, _bed.SettingsService, new MediaIssueReader(_bed.Context, _bed.Names), _bed.Names, _bed.AccessFilter);

        var result = await handler.Handle(new GetAdminMediaRequestsQuery(), CancellationToken.None);

        result.RequestsEnabled.Should().Be(enabled);
    }

    // ---- Validators ---------------------------------------------------------------------------

    private static bool IsValid(UserMediaRequestPolicyDto policy, Guid? userId = null) =>
        new UpdateUserMediaRequestPolicyCommandValidator()
            .Validate(new UpdateUserMediaRequestPolicyCommand(userId ?? Guid.NewGuid(), policy)).IsValid;

    private static UserMediaRequestPolicyDto WithQuota(string kind, MediaRequestQuotaOverrideDto quota) =>
        new() { Quotas = new Dictionary<string, MediaRequestQuotaOverrideDto> { [kind] = quota } };

    [Test]
    public void PolicyValidator_ShouldAcceptAPolicyThatFollowsTheServer() =>
        IsValid(new UserMediaRequestPolicyDto()).Should().BeTrue();

    [Test]
    public void PolicyValidator_ShouldAcceptEveryKindOfOverride()
    {
        IsValid(WithQuota(MediaRequestQuotaKinds.Movie, new() { Mode = MediaRequestQuotaMode.Custom, Limit = 5, Days = 30 })).Should().BeTrue();
        IsValid(WithQuota(MediaRequestQuotaKinds.Artist, new() { Mode = MediaRequestQuotaMode.Unlimited, Limit = 0, Days = 0 })).Should().BeTrue();
        IsValid(new UserMediaRequestPolicyDto { MusicRights = [] }).Should().BeTrue();
        IsValid(new UserMediaRequestPolicyDto { MusicRights = [.. MediaRequestRights.Music] }).Should().BeTrue();
        IsValid(new UserMediaRequestPolicyDto { MovieRights = [] }).Should().BeTrue();
        IsValid(new UserMediaRequestPolicyDto { MovieRights = [MediaRequestRights.MovieRequest] }).Should().BeTrue();
    }

    [Test]
    public void PolicyValidator_ShouldRefuseARightOfAnotherFamily_AsAMovieRight() =>
        IsValid(new UserMediaRequestPolicyDto { MovieRights = [MediaRequestRights.MusicAlbum] }).Should().BeFalse();

    [Test]
    public void SettingsValidator_ShouldAcceptNoMovieRight_AndRefuseAnUnknownOne()
    {
        var validator = new UpdateDiscoverySettingsCommandValidator();

        validator.Validate(new UpdateDiscoverySettingsCommand(new DiscoverySettingsDto
        {
            DefaultRequestRights = new MediaRequestRightsDto { Movies = [] }
        })).IsValid.Should().BeTrue();
        validator.Validate(new UpdateDiscoverySettingsCommand(new DiscoverySettingsDto
        {
            DefaultRequestRights = new MediaRequestRightsDto { Movies = ["movie.everything"] }
        })).IsValid.Should().BeFalse();
    }

    [Test]
    public void PolicyValidator_ShouldRefuseAnEmptyAccount() =>
        IsValid(new UserMediaRequestPolicyDto(), Guid.Empty).Should().BeFalse();

    [Test]
    public void PolicyValidator_ShouldRefuseAnUnknownKind() =>
        IsValid(WithQuota("book", new() { Mode = MediaRequestQuotaMode.Unlimited })).Should().BeFalse();

    [Test]
    public void PolicyValidator_ShouldRefuseAnUnknownMode() =>
        IsValid(WithQuota(MediaRequestQuotaKinds.Movie, new() { Mode = (MediaRequestQuotaMode)42 })).Should().BeFalse();

    [TestCase(0, 7)]
    [TestCase(UpdateDiscoverySettingsCommandValidator.MaxQuotaLimit + 1, 7)]
    [TestCase(1, 0)]
    [TestCase(1, UpdateDiscoverySettingsCommandValidator.MaxQuotaDays + 1)]
    public void PolicyValidator_ShouldRefuseACustomQuotaOutOfBounds(int limit, int days) =>
        IsValid(WithQuota(MediaRequestQuotaKinds.Movie, new() { Mode = MediaRequestQuotaMode.Custom, Limit = limit, Days = days }))
            .Should().BeFalse();

    [Test]
    public void PolicyValidator_ShouldRefuseAnUnknownRight() =>
        IsValid(new UserMediaRequestPolicyDto { MusicRights = ["music.everything"] }).Should().BeFalse();

    [Test]
    public void PolicyValidator_ShouldRefuseTooManyRights() =>
        IsValid(new UserMediaRequestPolicyDto { MusicRights = [.. MediaRequestRights.Music, MediaRequestRights.MusicAlbum] })
            .Should().BeFalse();

    [Test]
    public void SettingsValidator_ShouldRefuseAnUnknownDefaultRight()
    {
        var settings = new DiscoverySettingsDto { DefaultRequestRights = new MediaRequestRightsDto { Music = ["music.everything"] } };

        new UpdateDiscoverySettingsCommandValidator().Validate(new UpdateDiscoverySettingsCommand(settings))
            .IsValid.Should().BeFalse();
    }

    [Test]
    public void SettingsValidator_ShouldAcceptNoDefaultRightAtAll()
    {
        var settings = new DiscoverySettingsDto { DefaultRequestRights = new MediaRequestRightsDto { Music = [] } };

        new UpdateDiscoverySettingsCommandValidator().Validate(new UpdateDiscoverySettingsCommand(settings))
            .IsValid.Should().BeTrue();
    }

    [Test]
    public void SettingsValidator_ShouldRefuseNoDefaultRights()
    {
        var settings = new DiscoverySettingsDto { DefaultRequestRights = null! };

        new UpdateDiscoverySettingsCommandValidator().Validate(new UpdateDiscoverySettingsCommand(settings))
            .IsValid.Should().BeFalse();
    }
}
