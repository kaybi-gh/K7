using K7.Clients.Shared.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Requests;
using K7.Shared.Dtos.Users;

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

    [TestCase(UsersOrderingOption.Name, null, "adam,never,zoe")]
    [TestCase(UsersOrderingOption.LastSeenDesc, null, "zoe,adam,never")]
    [TestCase(UsersOrderingOption.CreatedAsc, 30, "adam,never")]
    public void Users_ShouldBeSortedAndFiltered_WhenTheServerDoesNot(UsersOrderingOption sort, int? inactiveDays, string expected)
    {
        UserDto[] users = [User("zoe", 100, 1), User("never", 80, null), User("adam", 90, 40)];

        var kept = UserListFilter.Apply(users, new() { Sort = sort, InactiveDays = inactiveDays }, _day);

        string.Join(',', kept.Select(u => u.UserName)).Should().Be(expected);
    }

    [Test]
    public void LibraryGroups_ShouldMatchTheirLibraries_WhenTheServerOnlySendsIds()
    {
        var films = new LibraryDto
        {
            Id = Guid.NewGuid(),
            Title = "Films",
            MediaType = LibraryMediaType.Movie,
            MetadataProviderName = "tmdb",
            MetadataLanguage = "fr",
            MetadataFallbackLanguage = "en",
            LibraryGroupId = Guid.NewGuid()
        };
        var group = SettingsListFilters.WithLibraries(
            new LibraryGroupDto { Id = films.LibraryGroupId, Title = "Cinema", MediaType = films.MediaType, LibraryIds = [films.Id] },
            [films]);

        group.Libraries.Should().ContainSingle().Which.Title.Should().Be("Films");
        SettingsListFilters.Apply([group], new LibraryGroupsPageRequest { Search = "film" }).Should().ContainSingle();
        SettingsListFilters.Apply([group], new LibraryGroupsPageRequest { MediaType = LibraryMediaType.Music }).Should().BeEmpty();
        SettingsListFilters.Apply([films], new LibrariesPageRequest { IsRemote = false }).Should().ContainSingle();
        SettingsListFilters.Apply([films], new LibrariesPageRequest { IsRemote = true }).Should().BeEmpty();
    }

    private static UserDto User(string name, int createdDaysAgo, int? seenDaysAgo) => new()
    {
        Id = Guid.NewGuid(),
        UserName = name,
        Role = "User",
        Created = _day.AddDays(-createdDaysAgo),
        LastSeen = seenDaysAgo is { } days ? _day.AddDays(-days) : null,
        IsActive = true,
        IsGuest = false,
        HasPin = false,
        CapabilityOverrides = [],
        LibraryExclusions = [],
        MediaExclusions = []
    };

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
