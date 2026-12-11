using K7.Server.Application.Features.Discovery.Queries.GetDiscoveryAvailability;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.UnitTests.Features.Discovery;

/// <summary>The reminder of the quotas on the Discover page, read with what the account may use.</summary>
[TestFixture]
public class DiscoveryQuotaReminderTests
{
    private DiscoveryTestBed _bed = null!;

    [SetUp]
    public void SetUp() => _bed = new DiscoveryTestBed();

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private Task<DiscoveryAvailabilityDto> AvailabilityAsync() =>
        new GetDiscoveryAvailabilityQueryHandler(_bed.Access, _bed.CurrentUser, _bed.Policy, _bed.Quota)
            .Handle(new GetDiscoveryAvailabilityQuery(), CancellationToken.None);

    [Test]
    public async Task Availability_ShouldSayWhatIsLeft_OfEachKindWithALimit()
    {
        _bed.Settings = _bed.Settings with { MovieQuotaLimit = 5, MovieQuotaDays = 7, SerieQuotaLimit = 4, SerieQuotaDays = 30 };
        var oldest = _bed.Time.GetUtcNow().AddDays(-3);
        _bed.AddRequest(MediaType.Movie, "1", requestedAt: oldest);
        _bed.AddRequest(MediaType.Movie, "2");
        _bed.AddRequest(MediaType.Serie, "3").Seasons = "1,2";
        await _bed.SaveAsync();

        var quotas = (await AvailabilityAsync()).Quotas;

        quotas.Select(q => q.MediaType).Should().Equal(MediaType.Movie, MediaType.Serie);
        var movies = quotas[0];
        movies.Should().Match<MediaRequestQuotaStatusDto>(q => q.Limit == 5 && q.Remaining == 3 && q.Days == 7);
        movies.NextReturnAt.Should().Be(oldest.AddDays(7), "the oldest request leaves the period first");
        quotas[1].Remaining.Should().Be(2, "a series counts its seasons");
    }

    [Test]
    public async Task Availability_ShouldGiveNoReturnTime_WhenNothingCounts()
    {
        _bed.Settings = _bed.Settings with { MusicQuotaLimit = 2 };
        _bed.AddRequest(MediaType.MusicAlbum, "1", requestedAt: _bed.Time.GetUtcNow().AddDays(-30));
        await _bed.SaveAsync();

        var album = (await AvailabilityAsync()).Quotas.Single();

        album.Should().Match<MediaRequestQuotaStatusDto>(q => q.MediaType == MediaType.MusicAlbum && q.Remaining == 2 && q.NextReturnAt == null);
    }

    [Test]
    public async Task Availability_ShouldLeaveOutTheQuotas_OfAnAdministrator()
    {
        _bed.Settings = _bed.Settings with { MovieQuotaLimit = 5 };
        _bed.SignInAs(_bed.UserId, Roles.Administrator);

        (await AvailabilityAsync()).Quotas.Should().BeEmpty();
    }

    [Test]
    public async Task Availability_ShouldLeaveOutTheQuotas_WhenRequestsAreOff()
    {
        _bed.Settings = _bed.Settings with { MovieQuotaLimit = 5, RequestsEnabled = false };

        (await AvailabilityAsync()).Quotas.Should().BeEmpty();
    }

    [Test]
    public async Task Availability_ShouldLeaveOutAKind_WithoutALimitOrARightToUseIt()
    {
        _bed.Settings = _bed.Settings with { MovieQuotaLimit = 5, ArtistQuotaLimit = 1 };
        await _bed.Policy.SetAsync(_bed.UserId, new UserMediaRequestPolicyDto
        {
            MusicRights = [MediaRequestRights.MusicAlbum],
            Quotas = new() { [MediaRequestQuotaKinds.Movie] = new MediaRequestQuotaOverrideDto { Mode = MediaRequestQuotaMode.Unlimited } }
        });

        (await AvailabilityAsync()).Quotas.Should().BeEmpty("movies are unlimited for the account and it may not ask for artists");
    }
}
