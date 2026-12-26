using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.MediaShares.Queries.GetMediaSharesPage;
using K7.Server.Application.Features.MediaShares.Services;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Requests;

namespace K7.Server.Application.UnitTests.Features.MediaShares;

[TestFixture]
public class GetMediaSharesPageTests
{
    private readonly DateTimeOffset _now = DateTimeOffset.UtcNow;

    private MediaShareTestDatabase _database = null!;
    private IMediaShareManager _manager = null!;
    private IIdentityService _identity = null!;
    private Guid _otherId;

    [SetUp]
    public void SetUp()
    {
        _database = new MediaShareTestDatabase();
        _otherId = Guid.NewGuid();
        _database.Context.Users.Add(new User { Id = _otherId, DisplayName = "Grace" });
        _database.Context.SaveChanges();

        _manager = Substitute.For<IMediaShareManager>();
        _manager.RequireActorAsync(Arg.Any<CancellationToken>()).Returns(new ShareActor(_database.CreatorId, IsAdmin: true));
        _manager.GetUsersWhoCanShareAsync(default!).ReturnsForAnyArgs(new HashSet<Guid> { _database.CreatorId });
        _identity = Substitute.For<IIdentityService>();
        _identity.GetUserNamesAsync(default!).ReturnsForAnyArgs(new Dictionary<string, string?>());

        _database.AddShare(_database.MovieId, "active", s => s.Label = "active");
        _database.AddShare(_database.Episode1Id, "revoked", s => (s.Label, s.RevokedAt, s.ExpiresAt) = ("revoked", _now, _now.AddDays(-1)));
        _database.AddShare(_database.AlbumId, "expired", s => (s.Label, s.ExpiresAt, s.ConsumedAt) = ("expired", _now.AddDays(-1), _now));
        _database.AddShare(_database.MovieId, "consumed", s => (s.Label, s.ConsumedAt, s.ExpiresAt) = ("consumed", _now, _now.AddDays(1)));
        _database.AddShare(_database.MovieId, "exhausted", s => (s.Label, s.MaxAccessCount, s.AccessCount) = ("exhausted", 2, 2));
        _database.AddShare(_database.TrackId, "suspended", s => (s.Label, s.CreatedByUserId) = ("suspended", _otherId));
    }

    [TearDown]
    public void TearDown() => _database.Dispose();

    [TestCase(MediaShareStatus.Active)]
    [TestCase(MediaShareStatus.Revoked)]
    [TestCase(MediaShareStatus.Expired)]
    [TestCase(MediaShareStatus.Consumed)]
    [TestCase(MediaShareStatus.Exhausted)]
    [TestCase(MediaShareStatus.Suspended)]
    public async Task Handle_ShouldAgreeWithTheShownStatus_WhenFilteredOnIt(MediaShareStatus status)
    {
        var page = await HandleAsync(new() { All = true, Status = status });

        page.Should().ContainSingle();
        page[0].Status.Should().Be(status);
        page[0].Label.Should().BeEquivalentTo(status.ToString());
    }

    [TestCase("serie", "revoked")]
    [TestCase("artist", "expired")]
    [TestCase("grac", "suspended")]
    [TestCase("EXHAUST", "exhausted")]
    public async Task Handle_ShouldLookInTheMediaItsParentAndTheCreator_WhenSearching(string search, string expected) =>
        (await HandleAsync(new() { All = true, Search = search })).Select(s => s.Label).Should().Equal(expected);

    [Test]
    public async Task Handle_ShouldKeepTheCreatorAndTheMediaType_WhenFiltered()
    {
        (await HandleAsync(new() { All = true, CreatorId = _otherId })).Should().ContainSingle();
        (await HandleAsync(new() { All = true, MediaType = MediaType.Movie })).Should().HaveCount(3);
    }

    [Test]
    public async Task Handle_ShouldKeepToTheUser_WhenNotAskedForAll() =>
        (await HandleAsync(new())).Should().HaveCount(5);

    [Test]
    public async Task Handle_ShouldCountEverything_WhenItReturnsOnePage()
    {
        var pages = new List<Guid>();
        for (var number = 1; number <= 3; number++)
        {
            var page = await Handler().Handle(
                new() { All = true, PageNumber = number, PageSize = 2, Sort = MediaSharesOrderingOption.LastAccessedDesc },
                CancellationToken.None);
            page.TotalCount.Should().Be(6);
            page.TotalPages.Should().Be(3);
            pages.AddRange(page.Items.Select(s => s.Id));
        }

        pages.Should().HaveCount(6).And.OnlyHaveUniqueItems();
    }

    private async Task<List<K7.Shared.Dtos.Shares.MediaShareDto>> HandleAsync(GetMediaSharesPageQuery query) =>
        [.. (await Handler().Handle(query, CancellationToken.None)).Items];

    private GetMediaSharesPageQueryHandler Handler() => new(
        _database.Context, _identity, _manager, new AccountNameResolver(_database.Context, _identity), TimeProvider.System);
}
