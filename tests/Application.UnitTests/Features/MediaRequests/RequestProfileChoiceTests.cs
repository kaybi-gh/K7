using Ardalis.GuardClauses;
using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.MediaRequests.Commands.CreateMediaRequest;
using K7.Server.Application.Features.MediaRequests.Queries.GetDestinationProfiles;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Application.Features.MediaRequests.Services.Arr;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Features.MediaRequests;

/// <summary>The advanced right to choose the quality profile of a request.</summary>
[TestFixture]
public class RequestProfileChoiceTests
{
    private DiscoveryTestBed _bed = null!;
    private CreateMediaRequestCommandHandler _create = null!;
    private GetDestinationProfilesQueryHandler _profiles = null!;
    private Guid _films;

    [SetUp]
    public async Task SetUp()
    {
        _bed = new DiscoveryTestBed();
        var events = new MediaRequestEventPublisher(
            _bed.Names, Substitute.For<IDomainEventPublisher>(), NullLogger<MediaRequestEventPublisher>.Instance);
        _create = new CreateMediaRequestCommandHandler(
            _bed.Context, _bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.States, _bed.Quota, _bed.Policy, _bed.Seasons,
            _bed.SerieFollows, _bed.Processor, _bed.Gate, _bed.Submissions, events, _bed.Destinations, _bed.SettingsService, _bed.Time, _bed.Names);
        _profiles = new GetDestinationProfilesQueryHandler(
            _bed.Context, _bed.CurrentUser, _bed.Access, _bed.SettingsService, _bed.Policy, _bed.Destinations);

        _bed.Settings = _bed.Settings with
        {
            Services = [new MediaServiceDto { Id = "radarr", Kind = MediaServiceKinds.Radarr, Name = "Radarr", BaseUrl = "http://radarr:7878", ApiKey = "movie-key" }]
        };
        _bed.Api.ReadOptionsAsync(Arg.Any<ArrConnection>(), Arg.Any<CancellationToken>()).Returns(new ArrConnectionResultDto
        {
            Success = true,
            QualityProfiles = [new ArrQualityProfileDto { Id = 4, Name = "HD" }, new ArrQualityProfileDto { Id = 9, Name = "UHD" }]
        });
        var films = _bed.AddLibrary("Films", LibraryMediaType.Movie);
        _bed.AddDestination(films.Id, LibraryMediaType.Movie, "radarr", isDefault: true, qualityProfileId: 4, qualityProfileName: "HD");
        await _bed.SaveAsync();
        _films = films.Id;
        _bed.AddTitle(MediaType.Movie, "603", "The Matrix");
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private void GrantByDefault() =>
        _bed.Settings = _bed.Settings with { DefaultRequestRights = new MediaRequestRightsDto { Advanced = [MediaRequestRights.ProfileChoice] } };

    private Task<MediaRequestDto> AskAsync(int profileId) =>
        _create.Handle(new CreateMediaRequestCommand(MediaType.Movie, "603", new MediaRequestOptions { QualityProfileId = profileId }), CancellationToken.None);

    [Test]
    public async Task Create_ShouldKeepTheProfileChosen_WithItsName_WhenTheAccountHasTheRight()
    {
        GrantByDefault();

        await AskAsync(9);

        var request = await _bed.Context.MediaRequests.SingleAsync();
        request.DestinationLibraryId.Should().Be(_films);
        request.QualityProfileId.Should().Be(9);
        request.QualityProfileName.Should().Be("UHD");
    }

    [Test]
    public async Task Create_ShouldRefuseAnotherProfile_WhenTheAccountHasNotTheRight()
    {
        var act = () => AskAsync(9);

        (await act.Should().ThrowAsync<UnprocessableEntityException>()).Which.Message.Should().Be(MediaRequestErrorCodes.NotAllowedProfile);
        (await _bed.Context.MediaRequests.CountAsync()).Should().Be(0);
    }

    [Test]
    public async Task Create_ShouldTakeTheProfileOfTheLibrary_WhenTheOneAskedIsItsOwn()
    {
        await AskAsync(4);

        (await _bed.Context.MediaRequests.SingleAsync()).QualityProfileId.Should().Be(4, "asking the profile of the library needs no right");
    }

    [Test]
    public async Task Create_ShouldRefuseAProfileTheServiceDoesNotList()
    {
        GrantByDefault();

        var act = () => AskAsync(42);

        (await act.Should().ThrowAsync<UnprocessableEntityException>()).Which.Message.Should().Be(MediaRequestErrorCodes.ProfileNotAvailable);
    }

    [Test]
    public async Task Create_ShouldLetAnAdministratorChoose_WithoutTheRight()
    {
        _bed.SetRole(Roles.Administrator);

        await AskAsync(9);

        (await _bed.Context.MediaRequests.SingleAsync()).QualityProfileId.Should().Be(9);
    }

    [Test]
    public async Task Profiles_ShouldBeForbidden_WithoutTheRight()
    {
        var act = () => _profiles.Handle(new GetDestinationProfilesQuery(_films), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }

    [Test]
    public async Task Profiles_ShouldBeForbidden_WhenTheRequestsOfTheKindAreOff()
    {
        GrantByDefault();
        _bed.Settings = _bed.Settings with { MovieRequestsEnabled = false };

        var act = () => _profiles.Handle(new GetDestinationProfilesQuery(_films), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }

    [Test]
    public async Task Profiles_ShouldListTheProfilesOfTheService_WithTheOneOfTheLibrary()
    {
        GrantByDefault();

        var profiles = await _profiles.Handle(new GetDestinationProfilesQuery(_films), CancellationToken.None);

        profiles.Success.Should().BeTrue();
        profiles.Profiles.Select(p => p.Name).Should().Equal("HD", "UHD");
        profiles.DefaultProfileId.Should().Be(4);
    }

    [Test]
    public async Task Profiles_ShouldSayTheServiceDidNotAnswer()
    {
        GrantByDefault();
        _bed.Api.ReadOptionsAsync(Arg.Any<ArrConnection>(), Arg.Any<CancellationToken>())
            .Returns(new ArrConnectionResultDto { Success = false, Error = "down" });

        var profiles = await _profiles.Handle(new GetDestinationProfilesQuery(_films), CancellationToken.None);

        profiles.Success.Should().BeFalse();
        profiles.DefaultProfileId.Should().Be(4);
    }

    [Test]
    public async Task Profiles_ShouldBeNotFound_ForALibraryWithNoDestination()
    {
        GrantByDefault();

        var act = () => _profiles.Handle(new GetDestinationProfilesQuery(Guid.NewGuid()), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Test]
    public async Task Policy_ShouldGiveTheAccountItsOwnAdvancedRights_OverTheServer()
    {
        GrantByDefault();
        await _bed.Policy.SetAsync(_bed.UserId, new UserMediaRequestPolicyDto { AdvancedRights = [] });

        var access = await _bed.Access.GetAsync();

        (await _bed.Policy.MayChooseProfileAsync(_bed.UserId, access)).Should().BeFalse();
        MediaRequestPolicyService.Normalize(new UserMediaRequestPolicyDto { AdvancedRights = ["request.profile", "x"] })
            .AdvancedRights.Should().Equal(MediaRequestRights.ProfileChoice);
    }
}
