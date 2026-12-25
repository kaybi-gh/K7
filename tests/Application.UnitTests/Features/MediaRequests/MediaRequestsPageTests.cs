using K7.Server.Application.Features.MediaIssues.Services;
using K7.Server.Application.Features.MediaRequests.Queries.GetAdminMediaRequestsPage;
using K7.Server.Application.Features.MediaRequests.Queries.GetMyMediaRequestsPage;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.UnitTests.Features.MediaRequests;

/// <summary>The two lists of requests, page by page, over everything the server holds.</summary>
[TestFixture]
public class MediaRequestsPageTests
{
    private DiscoveryTestBed _bed = null!;
    private MediaIssueReader _issues = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new DiscoveryTestBed();
        _bed.SetRole(Roles.Administrator);
        _issues = new MediaIssueReader(_bed.Context, _bed.Names);
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private Task<MediaRequestsPageDto> AdminAsync(MediaRequestsPageRequest? filter = null, int page = 1, int size = 50) =>
        new GetAdminMediaRequestsPageQueryHandler(
                _bed.Context, _bed.CurrentUser, _bed.SettingsService, _bed.Requests, _issues, _bed.Names, _bed.Library, _bed.Time)
            .Handle(new GetAdminMediaRequestsPageQuery { Filter = filter ?? new(), PageNumber = page, PageSize = size }, CancellationToken.None);

    private Task<MediaRequestsPageDto> MineAsync(MediaRequestsPageRequest? filter = null, int page = 1, int size = 50) =>
        new GetMyMediaRequestsPageQueryHandler(
                _bed.Context, _bed.CurrentUser, _bed.SettingsService, _bed.States, _bed.Requests, _issues, _bed.Time)
            .Handle(new GetMyMediaRequestsPageQuery { Filter = filter ?? new(), PageNumber = page, PageSize = size }, CancellationToken.None);

    private MediaIssue AddIssue(string title, MediaIssueStatus status = MediaIssueStatus.Open, Guid? userId = null)
    {
        var issue = new MediaIssue
        {
            Id = Guid.NewGuid(),
            UserId = userId ?? _bed.UserId,
            MediaType = MediaType.Movie,
            Title = title,
            Category = MediaIssueCatalog.Categories.Video,
            Problem = MediaIssueCatalog.Problems.Stutter,
            Status = status,
            ReportedAt = _bed.Time.GetUtcNow()
        };
        _bed.Context.MediaIssues.Add(issue);
        return issue;
    }

    private SerieFollow AddFollow(string externalId, bool active)
    {
        var follow = new SerieFollow
        {
            Id = Guid.NewGuid(),
            UserId = _bed.UserId,
            Kind = SerieFollowKind.Upcoming,
            ProviderName = "tmdb",
            ExternalId = externalId,
            Title = $"Title {externalId}",
            IsActive = active
        };
        _bed.Context.SerieFollows.Add(follow);
        return follow;
    }

    [Test]
    public async Task Admin_ShouldListEveryRequestOnce_WhenThereAreMoreThanTheFormerLimit()
    {
        // The same date for all: only the key tells them apart.
        for (var i = 0; i < 620; i++)
            _bed.AddRequest(MediaType.Movie, $"{i}");
        await _bed.SaveAsync();

        var keys = new List<string>();
        for (var number = 1; number <= 7; number++)
        {
            var page = await AdminAsync(page: number, size: 100);
            page.TotalCount.Should().Be(620);
            keys.AddRange(page.Items.Select(e => e.Key));
        }

        keys.Should().HaveCount(620).And.OnlyHaveUniqueItems();
    }

    [Test]
    public async Task Admin_ShouldMixRequestsWishesFollowsAndProblems()
    {
        var request = _bed.AddRequest(MediaType.Movie, "1");
        _bed.AddWish(MediaType.Movie, "1");
        _bed.AddWish(MediaType.Serie, "2");
        var active = AddFollow("3", active: true);
        var waiting = AddFollow("4", active: false);
        var issue = AddIssue("Arrival");
        await _bed.SaveAsync();

        var page = await AdminAsync();

        page.Items.Select(e => e.Key).Should().BeEquivalentTo(
            $"{request.Id:N}", "series-2", $"follow-{active.Id:N}", $"follow-{waiting.Id:N}", $"issue-{issue.Id:N}");
        page.Items.Single(e => e.Request is not null).WishCount.Should().Be(1, "a requested title is one line");
        page.Items.Last().Key.Should().Be("series-2", "a title nobody asked for has no date");

        (await AdminAsync(new() { Status = MediaRequestStatus.Approved })).Items.Should().ContainSingle()
            .Which.SerieFollow!.Id.Should().Be(active.Id);
        (await AdminAsync(new() { Kind = RequestEntryKind.Wish })).Items.Should().ContainSingle().Which.Key.Should().Be("series-2");
        (await AdminAsync(new() { IssueStatus = MediaIssueStatus.Open })).Items.Should().ContainSingle()
            .Which.Issue!.Title.Should().Be("Arrival");
    }

    [Test]
    public async Task Admin_ShouldFilterOnTheStateItShows_WhenTheTitleReachedTheCatalog()
    {
        _bed.AddCatalogMovie("Dune", "1");
        _bed.AddRequest(MediaType.Movie, "1", MediaRequestStatus.Approved);
        _bed.AddRequest(MediaType.Movie, "2", MediaRequestStatus.Approved);
        _bed.AddWish(MediaType.Movie, "1");
        await _bed.SaveAsync();

        var available = await AdminAsync(new() { Status = MediaRequestStatus.Available });
        var approved = await AdminAsync(new() { Status = MediaRequestStatus.Approved });

        var arrived = available.Items.Should().ContainSingle().Subject;
        arrived.ExternalId.Should().Be("1");
        arrived.Request!.Status.Should().Be(MediaRequestStatus.Available);
        arrived.WishCount.Should().Be(0, "the wish came true");
        approved.Items.Should().ContainSingle().Which.ExternalId.Should().Be("2");
    }

    [Test]
    public async Task Admin_ShouldAgreeWithItsRows_ForEveryState()
    {
        foreach (var (status, index) in Enum.GetValues<MediaRequestStatus>().Select((s, i) => (s, i)))
        {
            _bed.AddRequest(MediaType.Movie, $"{10 + index}", status);
            _bed.AddCatalogMovie($"Movie {index}", $"{20 + index}");
            _bed.AddRequest(MediaType.Movie, $"{20 + index}", status);
        }

        await _bed.SaveAsync();

        // The state the filter reads from the light rows is the one the line shows.
        var total = 0;
        foreach (var status in Enum.GetValues<MediaRequestStatus>())
        {
            var page = await AdminAsync(new() { Status = status });
            page.Items.Should().OnlyContain(e => e.Status == status);
            total += page.TotalCount;
        }

        total.Should().Be((await AdminAsync()).TotalCount);
    }

    [Test]
    public async Task Admin_ShouldSearchTheNameOfTheRequester_AndMineShouldNot()
    {
        _bed.AddRequest(MediaType.Movie, "1");
        await _bed.SaveAsync();
        var name = (await AdminAsync()).Items.Single().UserName;
        name.Should().NotBeNullOrEmpty();

        (await AdminAsync(new() { Search = name })).TotalCount.Should().Be(1);
        (await MineAsync(new() { Search = name })).TotalCount.Should().Be(0);
    }

    [Test]
    public async Task Admin_ShouldFindALine_WhateverTheOtherFilters()
    {
        var request = _bed.AddRequest(MediaType.Movie, "1");
        _bed.AddRequest(MediaType.Movie, "2");
        await _bed.SaveAsync();

        var page = await AdminAsync(new() { Key = $"{request.Id:N}", Status = MediaRequestStatus.Declined });

        page.Items.Should().ContainSingle().Which.Request!.Id.Should().Be(request.Id);
    }

    [Test]
    public async Task Admin_ShouldListOnlyTheProblems_WhenRequestsAreOff()
    {
        _bed.Settings = new DiscoverySettingsDto { RequestsEnabled = false, IssuesEnabled = true };
        _bed.AddRequest(MediaType.Movie, "1");
        _bed.AddWish(MediaType.Movie, "2");
        AddIssue("Arrival");
        await _bed.SaveAsync();

        var page = await AdminAsync();

        page.RequestsEnabled.Should().BeFalse();
        page.IssuesEnabled.Should().BeTrue();
        page.Items.Should().ContainSingle().Which.Kind.Should().Be(RequestEntryKind.Problem);
    }

    [Test]
    public async Task Mine_ShouldListOnlyWhatTheAccountAskedOrJoined()
    {
        _bed.SetRole(Roles.User);
        var other = _bed.Catalog.AddOtherUser();
        var own = _bed.AddRequest(MediaType.Movie, "1");
        var joined = _bed.AddRequest(MediaType.Movie, "2", userId: other);
        joined.Participants.Add(new MediaRequestParticipant { RequestId = joined.Id, UserId = _bed.UserId, JoinedAt = _bed.Time.GetUtcNow() });
        _bed.AddRequest(MediaType.Movie, "3", userId: other);
        var issue = AddIssue("Arrival");
        AddIssue("Tenet", userId: other);
        await _bed.SaveAsync();

        var page = await MineAsync();

        page.TotalCount.Should().Be(3);
        page.Items.Select(e => e.Key).Should().BeEquivalentTo($"request-{own.Id:N}", $"request-{joined.Id:N}", $"issue-{issue.Id:N}");
        page.Items.Where(e => e.Request is not null).Should().OnlyContain(e => e.Request!.RequestedByUserId == _bed.UserId);
    }

    [Test]
    public async Task Mine_ShouldFilterOnTheStateItShows_WhenTheTitleReachedTheCatalog()
    {
        _bed.SetRole(Roles.User);
        _bed.AddCatalogMovie("Dune", "1");
        _bed.AddRequest(MediaType.Movie, "1", MediaRequestStatus.Approved);
        _bed.AddRequest(MediaType.Movie, "2", MediaRequestStatus.Approved);
        await _bed.SaveAsync();

        (await MineAsync(new() { Status = MediaRequestStatus.Available })).Items.Should().ContainSingle()
            .Which.Status.Should().Be(MediaRequestStatus.Available);
        (await MineAsync(new() { Status = MediaRequestStatus.Approved })).Items.Should().ContainSingle()
            .Which.ExternalId.Should().Be("2");
    }
}
