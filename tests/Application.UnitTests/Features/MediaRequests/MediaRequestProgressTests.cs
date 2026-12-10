using Ardalis.GuardClauses;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.MediaRequests.Queries.GetMediaRequestProgress;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.UnitTests.Features.MediaRequests;

[TestFixture]
public class MediaRequestProgressTests
{
    private DiscoveryTestBed _bed = null!;
    private IMediaRequestFulfiller _sonarr = null!;

    private static readonly DateTimeOffset _end = new(2026, 6, 1, 14, 0, 0, TimeSpan.Zero);

    [SetUp]
    public void SetUp()
    {
        _bed = new DiscoveryTestBed();
        _sonarr = Substitute.For<IMediaRequestFulfiller>();
        _sonarr.Name.Returns("sonarr");
        _bed.Fulfillers.Add(_sonarr);
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    // A series of three seasons at Sonarr: the first on the disk, the second arriving, the third waiting.
    private static FulfillmentProgress SeriesProgress() =>
        new(
            MediaRequestProgressStates.Downloading,
            50,
            _end,
            [
                new FulfillmentSeasonProgress(1, 10, 10, 0, MediaRequestProgressStates.Imported, 100, null),
                new FulfillmentSeasonProgress(2, 10, 2, 4, MediaRequestProgressStates.Downloading, 40, _end),
                new FulfillmentSeasonProgress(3, 20, 0, 0, MediaRequestProgressStates.Waiting, 0, null)
            ]);

    private MediaRequest SerieRequest(string? seasons, Guid? userId = null)
    {
        var request = _bed.AddRequest(MediaType.Serie, "95396", MediaRequestStatus.Approved, userId);
        request.Seasons = seasons;
        request.FulfillerName = "sonarr";
        request.FulfillerReference = "7";
        return request;
    }

    [Test]
    public async Task Progress_ShouldFollowTheSeasonsTheRequestAsks_AndAskTheServiceOnce()
    {
        _sonarr.GetProgressAsync("7", Arg.Any<CancellationToken>()).Returns(SeriesProgress());
        var firstTwo = SerieRequest("1,2");
        var third = SerieRequest("3", _bed.Catalog.AddOtherUser());

        var progress = await _bed.Progress.GetAsync(firstTwo);
        var waiting = await _bed.Progress.GetAsync(third);

        progress!.State.Should().Be(MediaRequestProgressStates.Downloading);
        progress.Seasons.Select(s => s.SeasonNumber).Should().Equal(1, 2);
        progress.Percent.Should().Be(70, "18 of 20 episodes counted, 10 there and 8 for the part of season 2 that arrived");
        progress.EstimatedCompletion.Should().Be(_end);
        progress.Seasons[1].DownloadingCount.Should().Be(4);
        waiting!.State.Should().Be(MediaRequestProgressStates.Waiting);
        waiting.Seasons.Should().ContainSingle().Which.SeasonNumber.Should().Be(3);
        await _sonarr.Received(1).GetProgressAsync("7", Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Progress_ShouldKeepEverySeason_ForTheWholeSeries()
    {
        _sonarr.GetProgressAsync("7", Arg.Any<CancellationToken>()).Returns(SeriesProgress());

        var progress = await _bed.Progress.GetAsync(SerieRequest(null));

        progress!.Percent.Should().Be(50);
        progress.Seasons.Should().HaveCount(3);
    }

    [Test]
    public async Task Progress_ShouldBeNull_WhenTheServiceDoesNotAnswerInTime()
    {
        _sonarr.GetProgressAsync("7", Arg.Any<CancellationToken>())
            .Returns<FulfillmentProgress?>(_ => throw new TaskCanceledException("HTTP timeout"));

        (await _bed.Progress.GetAsync(SerieRequest("1"))).Should().BeNull();
    }

    [Test]
    public void Combine_ShouldSayImported_OnlyWhenEverySeasonIsThere()
    {
        var done = MediaRequestProgressRules.Combine(
        [
            new FulfillmentSeasonProgress(1, 10, 10, 0, MediaRequestProgressStates.Imported, 100, null),
            new FulfillmentSeasonProgress(2, 8, 8, 0, MediaRequestProgressStates.Imported, 100, null)
        ]);
        var searching = MediaRequestProgressRules.Combine(
        [
            new FulfillmentSeasonProgress(1, 10, 10, 0, MediaRequestProgressStates.Imported, 100, null),
            new FulfillmentSeasonProgress(2, 10, 0, 0, MediaRequestProgressStates.Searching, 0, null)
        ]);

        done.State.Should().Be(MediaRequestProgressStates.Imported);
        done.Percent.Should().Be(100);
        searching.State.Should().Be(MediaRequestProgressStates.Searching);
        searching.Percent.Should().Be(50);
    }

    [Test]
    public async Task Query_ShouldGiveTheProgress_ToTheAuthorAndToAnAdministrator_AndHideItFromOthers()
    {
        _sonarr.GetProgressAsync("7", Arg.Any<CancellationToken>()).Returns(SeriesProgress());
        var request = SerieRequest("2");
        await _bed.SaveAsync();
        var handler = new GetMediaRequestProgressQueryHandler(_bed.Context, _bed.CurrentUser, _bed.Progress);

        var mine = await handler.Handle(new GetMediaRequestProgressQuery(request.Id), CancellationToken.None);
        _bed.SignInAs(_bed.Catalog.AddOtherUser());
        await _bed.SaveAsync();
        var someoneElse = () => handler.Handle(new GetMediaRequestProgressQuery(request.Id), CancellationToken.None);
        await someoneElse.Should().ThrowAsync<NotFoundException>();
        _bed.SetRole(Roles.Administrator);
        var asAdministrator = await handler.Handle(new GetMediaRequestProgressQuery(request.Id), CancellationToken.None);

        mine!.State.Should().Be(MediaRequestProgressStates.Downloading);
        asAdministrator.Should().BeEquivalentTo(mine);
    }
}
