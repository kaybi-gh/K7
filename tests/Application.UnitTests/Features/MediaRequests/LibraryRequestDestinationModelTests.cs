using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.UnitTests.Features.MediaRequests;

/// <summary>The table of destinations as the database keeps it (Sqlite in memory).</summary>
[TestFixture]
public class LibraryRequestDestinationModelTests
{
    private DiscoveryTestBed _bed = null!;

    [SetUp]
    public void SetUp() => _bed = new DiscoveryTestBed();

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public async Task SaveChanges_ShouldRefuseASecondDefault_WhenTheTypeHasOne()
    {
        var films = _bed.AddLibrary("Films", LibraryMediaType.Movie);
        var uhd = _bed.AddLibrary("Films 4K", LibraryMediaType.Movie);
        _bed.AddDestination(films.Id, LibraryMediaType.Movie, "radarr", isDefault: true);
        await _bed.SaveAsync();

        _bed.AddDestination(uhd.Id, LibraryMediaType.Movie, "radarr-2", isDefault: true);
        var act = () => _bed.SaveAsync();

        await act.Should().ThrowAsync<DbUpdateException>();
    }

    [Test]
    public async Task SaveChanges_ShouldKeepOneDefaultPerType_WhenTypesDiffer()
    {
        var films = _bed.AddLibrary("Films", LibraryMediaType.Movie);
        var series = _bed.AddLibrary("Series", LibraryMediaType.Serie);
        var uhd = _bed.AddLibrary("Films 4K", LibraryMediaType.Movie);
        _bed.AddDestination(films.Id, LibraryMediaType.Movie, "radarr", isDefault: true);
        _bed.AddDestination(series.Id, LibraryMediaType.Serie, "sonarr", isDefault: true, seriesType: "anime");
        _bed.AddDestination(uhd.Id, LibraryMediaType.Movie, "radarr-2");

        await _bed.SaveAsync();

        (await _bed.Context.LibraryRequestDestinations.CountAsync()).Should().Be(3);
    }

    [Test]
    public async Task SaveChanges_ShouldRefuseASecondDestination_WhenTheLibraryHasOne()
    {
        var films = _bed.AddLibrary("Films", LibraryMediaType.Movie);
        _bed.AddDestination(films.Id, LibraryMediaType.Movie, "radarr", isDefault: true);
        await _bed.SaveAsync();

        _bed.AddDestination(films.Id, LibraryMediaType.Movie, "radarr-2");
        var act = () => _bed.SaveAsync();

        await act.Should().ThrowAsync<DbUpdateException>();
    }

    [Test]
    public async Task DeletingALibrary_ShouldRemoveItsDestination_AndKeepTheRequestsWithoutIt()
    {
        var films = _bed.AddLibrary("Films", LibraryMediaType.Movie);
        _bed.AddDestination(films.Id, LibraryMediaType.Movie, "radarr", isDefault: true);
        var request = _bed.AddRequest(MediaType.Movie, "10");
        request.DestinationLibraryId = films.Id;
        request.QualityProfileId = 4;
        request.QualityProfileName = "UHD";
        var follow = new SerieFollow
        {
            Id = Guid.NewGuid(),
            UserId = _bed.UserId,
            Kind = SerieFollowKind.Upcoming,
            ProviderName = "tmdb",
            ExternalId = "20",
            Title = "Frieren",
            DestinationLibraryId = films.Id
        };
        _bed.Context.SerieFollows.Add(follow);
        await _bed.SaveAsync();

        await _bed.Context.Libraries.Where(l => l.Id == films.Id).ExecuteDeleteAsync();
        _bed.Context.ChangeTracker.Clear();

        (await _bed.Context.LibraryRequestDestinations.AnyAsync()).Should().BeFalse();
        var kept = await _bed.Context.MediaRequests.SingleAsync(r => r.Id == request.Id);
        kept.DestinationLibraryId.Should().BeNull();
        kept.QualityProfileName.Should().Be("UHD");
        (await _bed.Context.SerieFollows.SingleAsync(f => f.Id == follow.Id)).DestinationLibraryId.Should().BeNull();
    }
}
