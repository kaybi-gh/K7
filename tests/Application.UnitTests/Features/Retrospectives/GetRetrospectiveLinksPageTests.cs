using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.Retrospectives.Queries.GetRetrospectiveLinksPage;
using K7.Server.Domain.Entities.Retrospectives;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.UnitTests.Features.Retrospectives;

[TestFixture]
public class GetRetrospectiveLinksPageTests
{
    private RetrospectiveTestBed _bed = null!;
    private Guid _graceId;

    [SetUp]
    public void SetUp()
    {
        _bed = new RetrospectiveTestBed();
        _graceId = _bed.AddUser("grace");
        var now = _bed.Time.GetUtcNow();
        _bed.Context.RetrospectiveLinks.AddRange(
            Link(_bed.UserId, 2024),
            Link(_bed.UserId, 2025, expiresAt: now.AddDays(-1)),
            Link(_graceId, 2025, expiresAt: now.AddDays(-1), revokedAt: now));
        _bed.Context.SaveChanges();
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [TestCase(RetrospectiveLinkStatus.Active, 2024)]
    [TestCase(RetrospectiveLinkStatus.Expired, 2025)]
    [TestCase(RetrospectiveLinkStatus.Revoked, 2025)]
    public async Task Handle_ShouldAgreeWithTheShownStatus_WhenFilteredOnIt(RetrospectiveLinkStatus status, int year)
    {
        var links = await HandleAsync(new() { Status = status });

        links.Should().ContainSingle();
        links[0].Status.Should().Be(status);
        links[0].From.Year.Should().Be(year);
    }

    [TestCase("GRA", 1)]
    [TestCase("2025", 2)]
    [TestCase("1999", 0)]
    public async Task Handle_ShouldLookAtTheOwnerAndTheYear_WhenSearching(string search, int expected) =>
        (await HandleAsync(new() { Search = search })).Should().HaveCount(expected);

    [Test]
    public async Task Handle_ShouldSayWhoseLinkItIs_WhenFilteredOnAUser()
    {
        var links = await HandleAsync(new() { UserId = _graceId });

        links.Should().ContainSingle();
        links[0].OwnerId.Should().Be(_graceId);
        links[0].OwnerDisplayName.Should().Be("grace");
    }

    private static RetrospectiveLink Link(Guid userId, int year, DateTimeOffset? expiresAt = null, DateTimeOffset? revokedAt = null) => new()
    {
        Id = Guid.NewGuid(),
        UserId = userId,
        TokenHash = Guid.NewGuid().ToString("N"),
        PeriodFrom = new DateOnly(year, 1, 1),
        PeriodTo = new DateOnly(year, 12, 31),
        TimeZoneId = "UTC",
        ExpiresAt = expiresAt,
        RevokedAt = revokedAt
    };

    private async Task<List<K7.Shared.Dtos.RetrospectiveLinkDto>> HandleAsync(GetRetrospectiveLinksPageQuery query)
    {
        var identity = Substitute.For<IIdentityService>();
        var handler = new GetRetrospectiveLinksPageQueryHandler(
            _bed.Context, new AccountNameResolver(_bed.Context, identity), _bed.Time);
        return [.. (await handler.Handle(query, CancellationToken.None)).Items];
    }
}
