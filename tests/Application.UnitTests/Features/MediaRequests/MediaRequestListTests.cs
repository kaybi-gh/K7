using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.UnitTests.Features.MediaRequests;

/// <summary>The rules shared by the server and by a client in front of an older server.</summary>
[TestFixture]
public class MediaRequestListTests
{
    private static readonly DateTimeOffset _now = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private static MediaRequestDto Request(string title, int daysAgo, MediaType mediaType = MediaType.Movie, int requesters = 1) => new()
    {
        Id = Guid.NewGuid(),
        MediaType = mediaType,
        ExternalId = title,
        Title = title,
        Status = MediaRequestStatus.Pending,
        RequestedByUserId = Guid.NewGuid(),
        RequestedByName = $"Owner of {title}",
        RequesterCount = requesters,
        Created = _now.AddDays(-daysAgo)
    };

    private static WishDemandDto Wish(string title, int count) => new()
    {
        MediaType = MediaType.Movie,
        ExternalId = title,
        Title = title,
        UserCount = count
    };

    private static IEnumerable<string> Titles(AdminMediaRequestsDto data, MediaRequestsPageRequest request, bool searchRequesters = true) =>
        MediaRequestList.Apply(MediaRequestList.FromWhole(data).Items, request, _now, searchRequesters).Select(e => e.Title);

    [TestCase(MediaRequestsOrderingOption.CreatedDesc, "Beta", "Alpha", "Gamma", "Delta")]
    [TestCase(MediaRequestsOrderingOption.CreatedAsc, "Alpha", "Beta", "Gamma", "Delta")]
    [TestCase(MediaRequestsOrderingOption.MostWanted, "Gamma", "Alpha", "Delta", "Beta")]
    [TestCase(MediaRequestsOrderingOption.MostRequested, "Beta", "Alpha", "Gamma", "Delta")]
    [TestCase(MediaRequestsOrderingOption.Title, "Alpha", "Beta", "Delta", "Gamma")]
    public void Apply_ShouldOrderTheLines(MediaRequestsOrderingOption sort, params string[] expected)
    {
        var data = new AdminMediaRequestsDto
        {
            Requests = [Request("Alpha", daysAgo: 9), Request("Beta", daysAgo: 1, requesters: 4)],
            Demand = [Wish("Alpha", 3), Wish("Gamma", 5), Wish("Delta", 2)]
        };

        Titles(data, new() { Sort = sort }).Should().Equal(expected);
    }

    [Test]
    public void Apply_ShouldLeaveTheWishesOut_WhenAPeriodOrARequesterIsChosen()
    {
        var recent = Request("Recent", daysAgo: 2);
        var data = new AdminMediaRequestsDto { Requests = [recent, Request("Old", daysAgo: 20)], Demand = [Wish("Wished", 1)] };

        Titles(data, new() { PeriodDays = 7 }).Should().Equal("Recent");
        Titles(data, new() { RequesterId = recent.RequestedByUserId }).Should().Equal("Recent");
    }

    [Test]
    public void Apply_ShouldCountASeasonAsItsSeriesAndATrackAsItsAlbum()
    {
        var data = new AdminMediaRequestsDto
        {
            Requests = [Request("Serie", 1, MediaType.Serie), Request("Season", 2, MediaType.SerieSeason), Request("Track", 3, MediaType.MusicTrack)]
        };

        Titles(data, new() { MediaType = MediaType.Serie }).Should().Equal("Serie", "Season");
        Titles(data, new() { MediaType = MediaType.MusicAlbum }).Should().Equal("Track");
    }

    [Test]
    public void Apply_ShouldSearchTheRequester_OnlyForTheAdministrators()
    {
        var data = new AdminMediaRequestsDto { Requests = [Request("Dune", 1)] };

        Titles(data, new() { Search = "OWNER" }).Should().Equal("Dune");
        Titles(data, new() { Search = "OWNER" }, searchRequesters: false).Should().BeEmpty();
        Titles(data, new() { Search = " dun " }, searchRequesters: false).Should().Equal("Dune");
    }
}
