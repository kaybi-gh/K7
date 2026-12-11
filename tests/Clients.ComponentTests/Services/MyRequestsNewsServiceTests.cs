using System.Reflection;
using K7.Clients.Shared.Services;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Clients.ComponentTests.Services;

[TestFixture]
public sealed class MyRequestsNewsServiceTests
{
    private IDiscoveryService _discovery = null!;
    private K7HubClient _hub = null!;
    private MyRequestsNewsService _news = null!;
    private int _changes;

    [SetUp]
    public void SetUp()
    {
        _discovery = Substitute.For<IDiscoveryService>();
        Availability(requests: true);
        News(3);
        _hub = new K7HubClient(NullLogger<K7HubClient>.Instance);
        _news = new MyRequestsNewsService(_discovery, _hub);
        _changes = 0;
        _news.Changed += () => _changes++;
    }

    [TearDown]
    public async Task TearDown()
    {
        _news.Dispose();
        await _hub.DisposeAsync();
    }

    private void Availability(bool requests = false, bool issues = false) =>
        _discovery.GetDiscoveryAvailabilityAsync(Arg.Any<CancellationToken>())
            .Returns(new DiscoveryAvailabilityDto { RequestsEnabled = requests, IssuesEnabled = issues });

    private void News(int count) =>
        _discovery.GetMyMediaRequestNewsAsync(Arg.Any<CancellationToken>()).Returns(new MediaRequestNewsDto { Count = count });

    // The hub raises it when the server pushes a change of a request of the account.
    private void PushRequestUpdate()
    {
        var handler = (Action<MediaType, string, MediaRequestStatus>?)typeof(K7HubClient)
            .GetField(nameof(K7HubClient.MediaRequestUpdated), BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(_hub);
        handler!.Invoke(MediaType.Movie, "10", MediaRequestStatus.Available);
    }

    [Test]
    public async Task RefreshAsync_ShouldShowTheEntryAndTheCount_WhenRequestsAreOn()
    {
        await _news.RefreshAsync();

        _news.Shown.Should().BeTrue();
        _news.Count.Should().Be(3);
        _changes.Should().BeGreaterThan(0);
    }

    [Test]
    public async Task RefreshAsync_ShouldShowTheEntryWithoutACount_WhenOnlyProblemReportsAreOn()
    {
        Availability(issues: true);

        await _news.RefreshAsync();

        _news.Shown.Should().BeTrue();
        _news.Count.Should().Be(0);
    }

    [Test]
    public async Task RefreshAsync_ShouldReadWhatWaitsForAnAdministrator_WhenOnlyProblemReportsAreOn()
    {
        Availability(issues: true);
        _discovery.GetMyMediaRequestNewsAsync(Arg.Any<CancellationToken>())
            .Returns(new MediaRequestNewsDto { Count = 4, ToHandle = 2 });

        await _news.RefreshAsync();

        _news.ToHandle.Should().Be(2, "open problem reports wait for the administrator");
        _news.Count.Should().Be(0, "nothing is news while requests are off");
    }

    [Test]
    public async Task RefreshAsync_ShouldReadWhatWaitsForAnAdministrator_NextToTheNews()
    {
        Availability(requests: true);
        _discovery.GetMyMediaRequestNewsAsync(Arg.Any<CancellationToken>())
            .Returns(new MediaRequestNewsDto { Count = 1, ToHandle = 3 });
        var changes = 0;
        _news.Changed += () => changes++;

        await _news.RefreshAsync();

        _news.Count.Should().Be(1);
        _news.ToHandle.Should().Be(3);
        changes.Should().BeGreaterThan(0);

        _news.Reset();

        _news.ToHandle.Should().Be(0);
    }

    [Test]
    public async Task BeginViewing_ShouldKeepWhatWaitsForAnAdministrator_WhenTheNewsAreSeen()
    {
        Availability(requests: true);
        _discovery.GetMyMediaRequestNewsAsync(Arg.Any<CancellationToken>())
            .Returns(new MediaRequestNewsDto { Count = 2, ToHandle = 3 });
        await _news.RefreshAsync();

        using var viewing = _news.BeginViewing();

        _news.Count.Should().Be(0);
        _news.ToHandle.Should().Be(3, "looking at one's own requests decides nothing");
    }

    [Test]
    public async Task RefreshAsync_ShouldHideTheEntry_WhenTheAccountMayNotUseRequests()
    {
        Availability();

        await _news.RefreshAsync();

        _news.Shown.Should().BeFalse();
        _news.Count.Should().Be(0);
    }

    [Test]
    public async Task RefreshAsync_ShouldKeepWhatWasKnown_WhenTheServerCannotBeReached()
    {
        await _news.RefreshAsync();
        _discovery.GetDiscoveryAvailabilityAsync(Arg.Any<CancellationToken>())
            .Returns<DiscoveryAvailabilityDto>(_ => throw new HttpRequestException("down"));

        await _news.RefreshAsync();

        _news.Shown.Should().BeTrue();
        _news.Count.Should().Be(3);
    }

    [Test]
    public async Task BeginViewing_ShouldClearTheCountAndTellTheServer_WhenThePageOpens()
    {
        await _news.RefreshAsync();

        using (_news.BeginViewing())
        {
            _news.Count.Should().Be(0);
        }

        await _discovery.Received(1).MarkMyMediaRequestsSeenAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task PushedUpdate_ShouldRaiseTheCount_WhenThePageIsClosed()
    {
        await _news.RefreshAsync();
        News(4);

        PushRequestUpdate();

        _news.Count.Should().Be(4);
    }

    [Test]
    public async Task PushedUpdate_ShouldBeSeenAtOnce_WhenThePageIsOpen()
    {
        await _news.RefreshAsync();
        using var viewing = _news.BeginViewing();
        News(4);

        PushRequestUpdate();

        _news.Count.Should().Be(0);
        await _discovery.Received(2).MarkMyMediaRequestsSeenAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task PushedUpdate_ShouldCountAgain_WhenThePageWasClosed()
    {
        await _news.RefreshAsync();
        _news.BeginViewing().Dispose();
        News(1);

        PushRequestUpdate();

        _news.Count.Should().Be(1);
    }

    [Test]
    public async Task Reset_ShouldHideEverything_WhenTheAccountSignsOut()
    {
        await _news.RefreshAsync();

        _news.Reset();

        _news.Shown.Should().BeFalse();
        _news.Count.Should().Be(0);
    }
}
