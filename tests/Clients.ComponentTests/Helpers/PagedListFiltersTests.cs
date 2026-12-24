using K7.Clients.Shared.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Requests;

namespace K7.Clients.ComponentTests.Helpers;

/// <summary>What the client does itself with the whole list of a server without paging.</summary>
[TestFixture]
public class PagedListFiltersTests
{
    private static readonly DateTimeOffset _day = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static readonly RetrospectiveLinkDto[] _links =
    [
        Link("Ada", 2024, 1, RetrospectiveLinkStatus.Active),
        Link("Grace", 2025, 2, RetrospectiveLinkStatus.Revoked, openedOn: 5),
        Link("Ada", 2025, 3, RetrospectiveLinkStatus.Active, openedOn: 4)
    ];

    [TestCase(RetrospectiveLinksOrderingOption.CreatedDesc, new[] { 3, 2, 1 })]
    [TestCase(RetrospectiveLinksOrderingOption.CreatedAsc, new[] { 1, 2, 3 })]
    [TestCase(RetrospectiveLinksOrderingOption.LastAccessedDesc, new[] { 2, 3, 1 })]
    public void RetrospectiveLinks_ShouldBeSorted_WhenTheServerDoesNot(RetrospectiveLinksOrderingOption sort, int[] expected) =>
        Days(new() { Sort = sort }).Should().Equal(expected);

    [TestCase("gra", new[] { 2 })]
    [TestCase("2025", new[] { 3, 2 })]
    [TestCase("1999", new int[0])]
    public void RetrospectiveLinks_ShouldMatchTheOwnerOrTheYear_WhenSearching(string search, int[] expected) =>
        Days(new() { Search = search }).Should().Equal(expected);

    [Test]
    public void RetrospectiveLinks_ShouldGoByName_WhenTheServerSendsNoOwnerId() =>
        Days(new() { UserId = Guid.NewGuid(), Status = RetrospectiveLinkStatus.Active }, "Ada").Should().Equal(3, 1);

    private static IEnumerable<int> Days(RetrospectiveLinksPageRequest request, string? userName = null) =>
        RetrospectiveLinkListFilter.Apply(_links, request, userName).Select(l => l.Created.Day);

    private static RetrospectiveLinkDto Link(
        string owner, int year, int day, RetrospectiveLinkStatus status, int? openedOn = null) => new()
    {
        Id = Guid.NewGuid(),
        From = new DateOnly(year, 1, 1),
        To = new DateOnly(year, 12, 31),
        Created = _day.AddDays(day - 1),
        Status = status,
        LastAccessedAt = openedOn is { } opened ? _day.AddDays(opened) : null,
        OwnerDisplayName = owner
    };
}
