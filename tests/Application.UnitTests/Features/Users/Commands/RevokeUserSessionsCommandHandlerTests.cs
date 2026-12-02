using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Users.Commands.RevokeUserSessions;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Devices;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;
using K7.Server.Infrastructure.Database.Context.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.UnitTests.Features.Users.Commands;

[TestFixture]
public class RevokeUserSessionsCommandHandlerTests
{
    private SqliteConnection _connection = null!;
    private ApplicationDbContext _context = null!;
    private User _owner = null!;
    private Device _kept = null!;
    private Device _other = null!;

    [SetUp]
    public async Task SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        await _connection.OpenAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(_connection)
            .Options;
        _context = new ApplicationDbContext(options);
        await _context.Database.EnsureCreatedAsync();

        _owner = new User { Id = Guid.NewGuid(), IdentityUserId = "owner-identity", DisplayName = "Owner" };
        _kept = Device("phone", "auth-kept");
        _other = Device("tv", "auth-other");
        _kept.Users.Add(_owner);
        _other.Users.Add(_owner);
        _context.Users.Add(_owner);
        _context.Devices.AddRange(_kept, _other);
        await _context.SaveChangesAsync();
    }

    [TearDown]
    public async Task TearDown()
    {
        await _context.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Test]
    public async Task Handle_ShouldDropOtherDevices_WhenTheCallerKeepsTheirSession()
    {
        var sessions = Substitute.For<IUserSessionService>();
        var binder = Substitute.For<IDeviceSessionBinder>();
        binder.GetBindableAuthorizationIdAsync(Arg.Any<CancellationToken>()).Returns("auth-kept");
        var handler = new RevokeUserSessionsCommandHandler(
            _context,
            Caller(_owner.Id),
            Identity(isAdmin: false),
            binder,
            sessions);

        await handler.Handle(new RevokeUserSessionsCommand
        {
            UserId = _owner.Id,
            KeepDeviceId = _kept.Id
        }, CancellationToken.None);

        await sessions.Received(1).RevokeUserSessionsAsync(
            "owner-identity",
            "auth-kept",
            true,
            Arg.Any<CancellationToken>());

        var remaining = await _context.Devices.Select(device => device.Id).ToListAsync();
        remaining.Should().Equal(_kept.Id);
    }

    [Test]
    public async Task Handle_ShouldThrow_WhenTheCallerIsNotTheUserOrAnAdmin()
    {
        var handler = new RevokeUserSessionsCommandHandler(
            _context,
            Caller(Guid.NewGuid()),
            Identity(isAdmin: false),
            Substitute.For<IDeviceSessionBinder>(),
            Substitute.For<IUserSessionService>());

        var act = () => handler.Handle(new RevokeUserSessionsCommand { UserId = _owner.Id }, CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }

    private static Device Device(string name, string authorizationId) => new()
    {
        Id = Guid.NewGuid(),
        DeviceName = name,
        ClientType = ClientType.Native,
        LastSeen = DateTimeOffset.UtcNow,
        AuthorizationId = authorizationId
    };

    private static IUser Caller(Guid userId)
    {
        var user = Substitute.For<IUser>();
        user.GetIdAsync(Arg.Any<CancellationToken>()).Returns(userId);
        user.IsInRole(Roles.Administrator).Returns(false);
        user.IdentityId.Returns("owner-identity");
        return user;
    }

    private static IIdentityService Identity(bool isAdmin)
    {
        var identity = Substitute.For<IIdentityService>();
        identity.IsInRoleAsync(Arg.Any<string>(), Roles.Administrator).Returns(isAdmin);
        return identity;
    }
}
