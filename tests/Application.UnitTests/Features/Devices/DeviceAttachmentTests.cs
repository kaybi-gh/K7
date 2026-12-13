using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Models;
using K7.Server.Application.Features.Devices.Commands.AttachDeviceToCurrentUser;
using K7.Server.Application.Features.Devices.Commands.CreateDevice;
using K7.Server.Application.Features.Devices.Commands.EnsureOpenSubsonicDevice;
using K7.Server.Domain.Entities.Devices;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;
using K7.Server.Infrastructure.Database.Context.Data;
using K7.Shared.Dtos.Requests;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ValidationException = K7.Server.Application.Common.Exceptions.ValidationException;

namespace K7.Server.Application.UnitTests.Features.Devices;

[TestFixture]
public class DeviceAttachmentTests
{
    private SqliteConnection _connection = null!;
    private ApplicationDbContext _context = null!;
    private User _owner = null!;
    private User _intruder = null!;
    private Device _openSubsonicDevice = null!;
    private Device _nativeDevice = null!;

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
        _intruder = new User { Id = Guid.NewGuid(), IdentityUserId = "intruder-identity", DisplayName = "Intruder" };
        _openSubsonicDevice = NewDevice(
            EnsureOpenSubsonicDeviceCommandHandler.BuildUniqueId(_owner.Id, "OpenSubsonic"), ClientType.External);
        _nativeDevice = NewDevice("android-id-of-the-owner", ClientType.Native);
        _openSubsonicDevice.Users.Add(_owner);
        _nativeDevice.Users.Add(_owner);
        _context.Users.AddRange(_owner, _intruder);
        _context.Devices.AddRange(_openSubsonicDevice, _nativeDevice);
        await _context.SaveChangesAsync();
    }

    [TearDown]
    public async Task TearDown()
    {
        await _context.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Test]
    public async Task AttachDeviceToCurrentUser_ShouldReturnNotFound_WhenOpenSubsonicDeviceBelongsToSomeoneElse()
    {
        var result = await AttachAs(_intruder, _openSubsonicDevice.Id);

        result.Should().Be(new EmptyHttpContentResult(404));
        (await UserIdsOf(_openSubsonicDevice.Id)).Should().Equal(_owner.Id);
    }

    [Test]
    public async Task AttachDeviceToCurrentUser_ShouldSucceed_WhenOwnerAttachesOwnOpenSubsonicDevice()
    {
        var result = await AttachAs(_owner, _openSubsonicDevice.Id);

        result.Should().Be(new EmptyHttpContentResult(204));
    }

    [Test]
    public async Task AttachDeviceToCurrentUser_ShouldAddUser_WhenNativeDeviceIsShared()
    {
        var result = await AttachAs(_intruder, _nativeDevice.Id);

        result.Should().Be(new EmptyHttpContentResult(204));
        (await UserIdsOf(_nativeDevice.Id)).Should().BeEquivalentTo([_owner.Id, _intruder.Id]);
    }

    [Test]
    public async Task CreateDevice_ShouldThrowValidation_WhenUniqueIdIsAnOpenSubsonicId()
    {
        var handler = new CreateDeviceCommandHandler(_context, Caller(_intruder), Binder());

        var act = () => handler.Handle(
            new CreateDeviceCommand { CreateDeviceRequest = Request(_openSubsonicDevice.DeviceUniqueId) },
            CancellationToken.None);

        await act.Should().ThrowAsync<ValidationException>();
    }

    [Test]
    public async Task CreateDevice_ShouldReturnExistingId_WhenNativeDeviceIsRegisteredAgain()
    {
        var handler = new CreateDeviceCommandHandler(_context, Caller(_owner), Binder());

        var result = await handler.Handle(
            new CreateDeviceCommand { CreateDeviceRequest = Request(_nativeDevice.DeviceUniqueId) },
            CancellationToken.None);

        result.Should().BeOfType<CreatedHttpContentResult>()
            .Which.Location.Should().Contain(_nativeDevice.Id.ToString());
    }

    [TestCase("opensubsonic:11111111-1111-1111-1111-111111111111:abc")]
    [TestCase("OpenSubsonic:anything")]
    [TestCase("  opensubsonic:anything")]
    public void CreateDeviceValidator_ShouldReject_WhenUniqueIdIsReserved(string uniqueId)
    {
        var validator = new CreateDeviceCommandValidator();

        var result = validator.Validate(new CreateDeviceCommand { CreateDeviceRequest = Request(uniqueId) });

        result.IsValid.Should().BeFalse();
    }

    [TestCase(null)]
    [TestCase("android-id")]
    public void CreateDeviceValidator_ShouldAccept_WhenUniqueIdIsNotReserved(string? uniqueId)
    {
        var validator = new CreateDeviceCommandValidator();

        var result = validator.Validate(new CreateDeviceCommand { CreateDeviceRequest = Request(uniqueId) });

        result.IsValid.Should().BeTrue();
    }

    private async Task<HttpContentResult> AttachAs(User caller, Guid deviceId)
    {
        var handler = new AttachDeviceToCurrentUserCommandHandler(_context, Caller(caller), Binder());
        return await handler.Handle(new AttachDeviceToCurrentUserCommand { DeviceId = deviceId }, CancellationToken.None);
    }

    private async Task<List<Guid>> UserIdsOf(Guid deviceId)
    {
        return await _context.Devices
            .AsNoTracking()
            .Where(d => d.Id == deviceId)
            .SelectMany(d => d.Users.Select(u => u.Id))
            .ToListAsync();
    }

    private static CreateDeviceRequest Request(string? uniqueId) => new()
    {
        DeviceUniqueId = uniqueId,
        DeviceName = "Probe",
        ClientType = ClientType.Native,
        PlaybackCapabilities = new CreateDeviceRequestPlaybackCapibilities()
    };

    private static Device NewDevice(string uniqueId, ClientType clientType) => new()
    {
        Id = Guid.NewGuid(),
        DeviceUniqueId = uniqueId,
        DeviceName = uniqueId,
        ClientType = clientType,
        LastSeen = DateTimeOffset.UtcNow
    };

    private static IUser Caller(User user)
    {
        var caller = Substitute.For<IUser>();
        caller.IdentityId.Returns(user.IdentityUserId);
        caller.Id.Returns(user.Id);
        caller.GetIdAsync(Arg.Any<CancellationToken>()).Returns(user.Id);
        return caller;
    }

    private static IDeviceSessionBinder Binder()
    {
        var binder = Substitute.For<IDeviceSessionBinder>();
        binder.GetBindableAuthorizationIdAsync(Arg.Any<CancellationToken>()).Returns((string?)null);
        return binder;
    }
}
