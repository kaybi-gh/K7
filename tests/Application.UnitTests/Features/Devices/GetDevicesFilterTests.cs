using K7.Server.Application.Common;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Devices.Commands.BulkDeleteDevices;
using K7.Server.Application.Features.Devices.Queries.GetDevices;
using K7.Server.Application.Features.Users.Commands.UpdateUserLastSeen;
using K7.Server.Domain.Common;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Devices;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;
using K7.Server.Infrastructure.Database.Context.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using DevicesOrderingOption = K7.Shared.Dtos.Requests.DevicesOrderingOption;

namespace K7.Server.Application.UnitTests.Features.Devices;

[TestFixture]
public class GetDevicesFilterTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    private SqliteConnection _connection = null!;
    private ApplicationDbContext _context = null!;
    private User _alice = null!;

    [SetUp]
    public async Task SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        await _connection.OpenAsync();
        _context = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_connection).Options);
        await _context.Database.EnsureCreatedAsync();

        _alice = new User { Id = Guid.NewGuid(), IdentityUserId = "alice-identity" };
        var current = Native("Current", ServerVersion.Current, "com.android.vending", 5);
        current.Users.Add(_alice);
        var web = NewDevice("Browser", ClientType.Web, 1);
        web.Users.Add(_alice);
        _context.Devices.AddRange(
            current,
            Native("Old", "0.0.1", "com.google.android.packageinstaller", 4),
            Native("Unknown", null, null, 3),
            Native("Obtainium", ServerVersion.Current, "dev.imranr.obtainium", 2),
            web,
            NewDevice(ShareVisitorDevice.Name, ClientType.Web, 0));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
    }

    [TearDown]
    public async Task TearDown()
    {
        await _context.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Test]
    public async Task Handle_ShouldKeepOldAndUnknownNativeApps_WhenOutdatedOnly() =>
        (await NamesAsync(Query() with { OutdatedOnly = true })).Should().Equal("Old", "Unknown");

    [TestCase(DeviceInstallSource.GooglePlay, "Current")]
    [TestCase(DeviceInstallSource.Sideload, "Old")]
    [TestCase(DeviceInstallSource.Other, "Obtainium")]
    public async Task Handle_ShouldKeepTheSource_WhenInstallSourceIsSet(DeviceInstallSource source, string expected) =>
        (await NamesAsync(Query() with { InstallSources = [source] })).Should().Equal(expected);

    [Test]
    public async Task Handle_ShouldHideShareVisitors_WhenExcluded() =>
        (await NamesAsync(Query() with { ExcludeShareVisitors = true }))
            .Should().Equal("Current", "Old", "Unknown", "Obtainium", "Browser");

    [TestCase("ALICE", new[] { "Current", "Browser" })]
    [TestCase("obtain", new[] { "Obtainium" })]
    [TestCase("nothing", new string[0])]
    public async Task Handle_ShouldMatchDeviceAndAccountNames_WhenSearching(string search, string[] expected) =>
        (await NamesAsync(Query() with { Search = search })).Should().Equal(expected);

    [Test]
    public async Task Handle_ShouldReturnEachDeviceOnce_WhenPagesShareTheSameDate()
    {
        for (var i = 0; i < 9; i++)
            _context.Devices.Add(NewDevice("Tie", ClientType.Web, 10));
        await _context.SaveChangesAsync();

        var ids = new List<Guid>();
        for (var page = 1; page <= 3; page++)
        {
            var result = await Handler().Handle(
                Query() with { PageNumber = page, PageSize = 5 }, CancellationToken.None);
            ids.AddRange(result.Items.Select(d => d.Id));
        }

        ids.Should().HaveCount(15).And.OnlyHaveUniqueItems();
    }

    [Test]
    public async Task BulkDelete_ShouldSignOutAndDelete_WhenSomeIdsAreGone()
    {
        var ids = await _context.Devices.Where(d => d.ClientType == ClientType.Web).Select(d => d.Id).ToListAsync();
        var sessions = Substitute.For<IUserSessionService>();

        await new BulkDeleteDevicesCommandHandler(_context, sessions)
            .Handle(new BulkDeleteDevicesCommand([.. ids, Guid.NewGuid()]), CancellationToken.None);

        (await _context.Devices.CountAsync()).Should().Be(4);
        await sessions.Received(ids.Count).RevokeAuthorizationAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task UpdateUserLastSeen_ShouldStampOnlyTheAccount_WhenItConnects()
    {
        _context.Users.Add(new User { Id = Guid.NewGuid(), IdentityUserId = "bob-identity" });
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        await new UpdateUserLastSeenCommandHandler(_context)
            .Handle(new UpdateUserLastSeenCommand("alice-identity"), CancellationToken.None);

        var seen = await _context.Users.Where(u => u.LastSeen != null).Select(u => u.Id).ToListAsync();
        seen.Should().Equal(_alice.Id);
    }

    [Test]
    public async Task Handle_ShouldStop_WhenTheCallerLeft()
    {
        using var left = new CancellationTokenSource();
        await left.CancelAsync();

        await Handler().Invoking(h => h.Handle(Query(), left.Token)).Should().ThrowAsync<OperationCanceledException>();
    }

    private static GetDevicesQuery Query() => new()
    {
        PageNumber = 1,
        PageSize = 20,
        OrderBy = [DevicesOrderingOption.LastSeenDesc]
    };

    private async Task<List<string?>> NamesAsync(GetDevicesQuery query) =>
        [.. (await Handler().Handle(query, CancellationToken.None)).Items.Select(d => d.DeviceName)];

    private GetDevicesQueryHandler Handler()
    {
        var user = Substitute.For<IUser>();
        user.IsInRole(Roles.Administrator).Returns(true);
        user.IdentityId.Returns("admin-identity");
        var identity = Substitute.For<IIdentityService>();
        identity.GetUserNamesAsync(default!).ReturnsForAnyArgs(
            new Dictionary<string, string?> { ["alice-identity"] = "alice" });
        return new GetDevicesQueryHandler(_context, user, identity);
    }

    private static Device Native(string name, string? version, string? source, int minutes)
    {
        var device = NewDevice(name, ClientType.Native, minutes);
        device.AppVersion = version;
        device.InstallSource = source;
        return device;
    }

    private static Device NewDevice(string name, ClientType client, int minutes) => new()
    {
        Id = Guid.NewGuid(),
        DeviceName = name,
        ClientType = client,
        LastSeen = _now.AddMinutes(minutes)
    };
}
