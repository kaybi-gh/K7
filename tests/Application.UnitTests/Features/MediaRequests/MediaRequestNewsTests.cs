using K7.Server.Application.Features.MediaRequests.Commands.MarkMyMediaRequestsSeen;
using K7.Server.Application.Features.MediaRequests.Queries.GetMyMediaRequestNews;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Settings;

namespace K7.Server.Application.UnitTests.Features.MediaRequests;

[TestFixture]
public class MediaRequestNewsTests
{
    private DiscoveryTestBed _bed = null!;

    [SetUp]
    public void SetUp() => _bed = new DiscoveryTestBed();

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private DateTimeOffset Now => _bed.Time.GetUtcNow();

    private GetMyMediaRequestNewsQueryHandler Query() =>
        new(_bed.Context, _bed.CurrentUser, _bed.SettingsService, _bed.UserSettings, _bed.Time);

    private MarkMyMediaRequestsSeenCommandHandler MarkSeen() =>
        new(_bed.CurrentUser, _bed.UserSettings, _bed.Time);

    private async Task<int> CountAsync() =>
        (await Query().Handle(new GetMyMediaRequestNewsQuery(), CancellationToken.None)).Count;

    /// <summary>A request of the account that reached <paramref name="status"/> at <paramref name="at"/>.</summary>
    private MediaRequest Changed(string externalId, MediaRequestStatus status, DateTimeOffset at, Guid? userId = null)
    {
        var request = _bed.AddRequest(MediaType.Movie, externalId, status, userId, requestedAt: at.AddDays(-1));
        request.LastModified = at;
        if (status == MediaRequestStatus.Declined)
            request.DecidedAt = at;
        if (status == MediaRequestStatus.Available)
            request.AvailableAt = at;
        return request;
    }

    [Test]
    public async Task Handle_ShouldCountRefusedFailedAndArrived_WhenTheAccountNeverLooked()
    {
        Changed("1", MediaRequestStatus.Declined, Now.AddHours(-3));
        Changed("2", MediaRequestStatus.Failed, Now.AddHours(-2));
        Changed("3", MediaRequestStatus.Available, Now.AddHours(-1));
        await _bed.SaveAsync();

        (await CountAsync()).Should().Be(3);
    }

    [TestCase(MediaRequestStatus.Pending)]
    [TestCase(MediaRequestStatus.Approved)]
    public async Task Handle_ShouldNotCountARequestOnItsWay_WhenItIsPendingOrApproved(MediaRequestStatus status)
    {
        Changed("1", status, Now.AddHours(-1));
        await _bed.SaveAsync();

        (await CountAsync()).Should().Be(0);
    }

    [Test]
    public async Task Handle_ShouldCountOnlyWhatChangedAfterTheLastVisit_WhenTheAccountLooked()
    {
        Changed("1", MediaRequestStatus.Declined, Now.AddHours(-5));
        Changed("2", MediaRequestStatus.Available, Now.AddHours(-1));
        await _bed.SaveAsync();
        await _bed.UserSettings.SetAsync<DateTimeOffset?>(_bed.UserId, UserSettingKeys.MediaRequestsSeenAt, Now.AddHours(-2));

        (await CountAsync()).Should().Be(1);
    }

    [Test]
    public async Task Handle_ShouldCountARequestTheAccountJoined_WhenItArrived()
    {
        var other = _bed.Catalog.AddOtherUser();
        var joined = Changed("1", MediaRequestStatus.Available, Now.AddHours(-1), userId: other);
        joined.AddRequester(_bed.UserId, Now.AddDays(-2));
        Changed("2", MediaRequestStatus.Available, Now.AddHours(-1), userId: other);
        await _bed.SaveAsync();

        (await CountAsync()).Should().Be(1, "only the request it joined is its own; the other one is not");
    }

    [Test]
    public async Task Handle_ShouldCountAnArtistOnce_WhenItsAlbumsArrived()
    {
        var artist = _bed.AddRequest(MediaType.MusicArtist, "artist", MediaRequestStatus.Available);
        artist.AvailableAt = Now.AddHours(-1);
        artist.LastModified = Now.AddHours(-1);
        var album = Changed("album", MediaRequestStatus.Available, Now.AddHours(-1));
        album.ParentRequestId = artist.Id;
        await _bed.SaveAsync();

        (await CountAsync()).Should().Be(1, "the list shows an artist as one line");
    }

    [Test]
    public async Task Handle_ShouldIgnoreOldChanges_WhenTheyAreOutsideTheWindow()
    {
        Changed("1", MediaRequestStatus.Declined, Now - MediaRequestNews.Window - TimeSpan.FromHours(1));
        Changed("2", MediaRequestStatus.Declined, Now - MediaRequestNews.Window + TimeSpan.FromHours(1));
        await _bed.SaveAsync();

        (await CountAsync()).Should().Be(1);
    }

    private async Task<int> ToHandleAsync() =>
        (await Query().Handle(new GetMyMediaRequestNewsQuery(), CancellationToken.None)).ToHandle;

    private void AddIssue(MediaIssueStatus status) =>
        _bed.Context.MediaIssues.Add(new MediaIssue
        {
            Id = Guid.NewGuid(),
            UserId = _bed.UserId,
            MediaType = MediaType.Movie,
            Title = "Dune",
            Category = "video",
            Problem = "stutter",
            Status = status,
            ReportedAt = Now
        });

    private void AddFollow(bool active) =>
        _bed.Context.SerieFollows.Add(new SerieFollow
        {
            Id = Guid.NewGuid(),
            UserId = _bed.UserId,
            Kind = SerieFollowKind.Upcoming,
            ProviderName = "tmdb",
            ExternalId = Guid.NewGuid().ToString("N"),
            Title = "Glass Orchard",
            IsActive = active
        });

    [Test]
    public async Task Handle_ShouldCountWhatWaitsForADecision_WhenTheAccountIsAnAdministrator()
    {
        var other = _bed.Catalog.AddOtherUser();
        _bed.AddRequest(MediaType.Movie, "1", MediaRequestStatus.Pending, other);
        _bed.AddRequest(MediaType.Movie, "2", MediaRequestStatus.Approved, other);
        var artist = _bed.AddRequest(MediaType.MusicArtist, "3", MediaRequestStatus.Pending, other);
        _bed.AddRequest(MediaType.MusicAlbum, "4", MediaRequestStatus.Pending, other).ParentRequestId = artist.Id;
        AddFollow(active: false);
        AddFollow(active: true);
        AddIssue(MediaIssueStatus.Open);
        AddIssue(MediaIssueStatus.Resolved);
        _bed.Settings = _bed.Settings with { IssuesEnabled = true };
        await _bed.SaveAsync();
        _bed.SetRole(Roles.Administrator);

        (await ToHandleAsync()).Should().Be(4, "a pending movie, an artist as one line, a follow that waits and an open report");
    }

    [Test]
    public async Task Handle_ShouldCountNothingToHandle_WhenTheAccountIsNotAnAdministrator()
    {
        _bed.AddRequest(MediaType.Movie, "1", MediaRequestStatus.Pending);
        AddIssue(MediaIssueStatus.Open);
        _bed.Settings = _bed.Settings with { IssuesEnabled = true };
        await _bed.SaveAsync();

        (await ToHandleAsync()).Should().Be(0);
    }

    [Test]
    public async Task Handle_ShouldCountOnlyWhatIsSwitchedOn_WhenAnAdministratorHasThingsToHandle()
    {
        _bed.AddRequest(MediaType.Movie, "1", MediaRequestStatus.Pending);
        AddIssue(MediaIssueStatus.Open);
        await _bed.SaveAsync();
        _bed.SetRole(Roles.Administrator);

        _bed.Settings = _bed.Settings with { RequestsEnabled = true, IssuesEnabled = false };
        (await ToHandleAsync()).Should().Be(1, "reports are off");

        _bed.Settings = _bed.Settings with { RequestsEnabled = false, IssuesEnabled = true };
        (await ToHandleAsync()).Should().Be(1, "requests are off, the report still waits");
    }

    [Test]
    public async Task Handle_ShouldCountNothing_WhenRequestsAreSwitchedOff()
    {
        Changed("1", MediaRequestStatus.Declined, Now.AddHours(-1));
        await _bed.SaveAsync();
        _bed.Settings = _bed.Settings with { RequestsEnabled = false };

        (await CountAsync()).Should().Be(0);
    }

    [Test]
    public async Task MarkSeen_ShouldClearTheCount_AndLetALaterChangeCountAgain()
    {
        Changed("1", MediaRequestStatus.Declined, Now.AddHours(-1));
        await _bed.SaveAsync();

        await MarkSeen().Handle(new MarkMyMediaRequestsSeenCommand(), CancellationToken.None);

        (await CountAsync()).Should().Be(0);
        (await _bed.UserSettings.GetAsync(_bed.UserId, UserSettingKeys.MediaRequestsSeenAt)).Should().Be(Now);

        _bed.Time.Advance(TimeSpan.FromHours(1));
        Changed("2", MediaRequestStatus.Available, Now);
        await _bed.SaveAsync();

        (await CountAsync()).Should().Be(1);
    }

    [Test]
    public async Task MarkSeen_ShouldOnlyClearTheCountOfItsAccount()
    {
        var other = _bed.Catalog.AddOtherUser();
        Changed("1", MediaRequestStatus.Declined, Now.AddHours(-1), userId: other);
        await _bed.SaveAsync();

        await MarkSeen().Handle(new MarkMyMediaRequestsSeenCommand(), CancellationToken.None);
        _bed.SignInAs(other);

        (await CountAsync()).Should().Be(1);
    }

    [TestCase(MediaRequestStatus.Declined, "decided")]
    [TestCase(MediaRequestStatus.Available, "available")]
    [TestCase(MediaRequestStatus.Failed, "modified")]
    [TestCase(MediaRequestStatus.Approved, null)]
    public void ChangedAt_ShouldTakeTheDateOfTheState(MediaRequestStatus status, string? expected)
    {
        var decided = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var available = decided.AddDays(1);
        var modified = decided.AddDays(2);

        var changedAt = MediaRequestNews.ChangedAt(status, decided, available, modified);

        changedAt.Should().Be(expected switch
        {
            "decided" => decided,
            "available" => available,
            "modified" => modified,
            _ => null
        });
    }

    [Test]
    public void Since_ShouldTakeTheLaterOfTheVisitAndTheWindow()
    {
        var now = new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);

        MediaRequestNews.Since(null, now).Should().Be(now - MediaRequestNews.Window);
        MediaRequestNews.Since(now.AddDays(-1), now).Should().Be(now.AddDays(-1));
        MediaRequestNews.Since(now.AddDays(-90), now).Should().Be(now - MediaRequestNews.Window);
    }
}
