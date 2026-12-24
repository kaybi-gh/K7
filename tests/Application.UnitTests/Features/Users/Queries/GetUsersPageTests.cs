using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Users.Queries.GetUsers;
using K7.Server.Application.Features.Users.Queries.GetUsersPage;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Users;
using K7.Server.Infrastructure.Database.Context.Data;
using K7.Shared.Dtos.Requests;
using MediatR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.UnitTests.Features.Users.Queries;

[TestFixture]
public class GetUsersPageTests
{
    private static readonly DateTimeOffset _now = DateTimeOffset.UtcNow;

    private SqliteConnection _connection = null!;
    private ApplicationDbContext _context = null!;
    private IIdentityService _identity = null!;
    private ISender _sender = null!;

    [SetUp]
    public async Task SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        await _connection.OpenAsync();
        _context = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_connection).Options);
        await _context.Database.EnsureCreatedAsync();

        _context.Users.AddRange(
            NewUser("zoe", createdDaysAgo: 100, seenDaysAgo: 1),
            NewUser("adam", createdDaysAgo: 90, seenDaysAgo: 40),
            NewUser("never", createdDaysAgo: 80, seenDaysAgo: null, isActive: false),
            NewUser("visitor", createdDaysAgo: 70, seenDaysAgo: 0),
            NewUser("fresh", createdDaysAgo: 2, seenDaysAgo: null));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        _identity = Substitute.For<IIdentityService>();
        _identity.GetUserNamesAsync(default!).ReturnsForAnyArgs(Known(name => (string?)name));
        _identity.GetEmailsAsync(default!).ReturnsForAnyArgs(Known(name => (string?)$"{name}@example.org"));
        _identity.GetRolesAsync(Arg.Any<IEnumerable<string>>()).Returns(Known<IReadOnlyList<string>>(name =>
            [name switch { "zoe" => Roles.Administrator, "visitor" => Roles.ShareVisitor, _ => Roles.User }]));
        _identity.GetLockoutEndsAsync(default!, default).ReturnsForAnyArgs(new Dictionary<string, DateTimeOffset?>());

        _sender = Substitute.For<ISender>();
        _sender.Send(Arg.Any<GetUsersQuery>(), Arg.Any<CancellationToken>()).Returns(call =>
            new GetUsersQueryHandler(_context, _identity).Handle(call.Arg<GetUsersQuery>(), CancellationToken.None));
    }

    [TearDown]
    public async Task TearDown()
    {
        await _context.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [TestCase(UsersOrderingOption.CreatedAsc, "zoe,adam,never,fresh")]
    [TestCase(UsersOrderingOption.CreatedDesc, "fresh,never,adam,zoe")]
    [TestCase(UsersOrderingOption.Name, "adam,fresh,never,zoe")]
    [TestCase(UsersOrderingOption.LastSeenDesc, "zoe,adam,never,fresh")]
    public async Task Handle_ShouldSortWithoutTheShareVisitor_WhenASortIsGiven(UsersOrderingOption sort, string expected) =>
        (await NamesAsync(new() { Sort = sort })).Should().Be(expected);

    [Test]
    public async Task Handle_ShouldCountFromTheCreation_WhenTheAccountWasNeverSeen() =>
        (await NamesAsync(new() { InactiveDays = 30 })).Should().Be("adam,never");

    [Test]
    public async Task Handle_ShouldFilter_WhenARoleAStatusOrATextIsGiven()
    {
        (await NamesAsync(new() { Role = Roles.Administrator })).Should().Be("zoe");
        (await NamesAsync(new() { IsActive = false })).Should().Be("never");
        (await NamesAsync(new() { Search = "ADAM@" })).Should().Be("adam");
    }

    [Test]
    public async Task Handle_ShouldCountEverything_WhenItReturnsOnePage()
    {
        var result = await HandleAsync(new() { PageNumber = 2, PageSize = 3 });

        result.Page.TotalCount.Should().Be(4);
        result.Page.Items.Select(u => u.UserName).Should().Equal("fresh");
    }

    private async Task<string> NamesAsync(GetUsersPageQuery query) =>
        string.Join(',', (await HandleAsync(query)).Page.Items.Select(u => u.UserName));

    private Task<GetUsersPageResult> HandleAsync(GetUsersPageQuery query) =>
        new GetUsersPageQueryHandler(_context, _identity, _sender, TimeProvider.System).Handle(query, CancellationToken.None);

    private static Dictionary<string, T> Known<T>(Func<string, T> value) =>
        new[] { "zoe", "adam", "never", "visitor", "fresh" }.ToDictionary(name => name, value);

    private static User NewUser(string name, int createdDaysAgo, int? seenDaysAgo, bool isActive = true) => new()
    {
        Id = Guid.NewGuid(),
        IdentityUserId = name,
        Created = _now.AddDays(-createdDaysAgo),
        LastSeen = seenDaysAgo is { } days ? _now.AddDays(-days) : null,
        IsActive = isActive
    };
}
