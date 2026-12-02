using K7.Server.Application.Features.Devices;
using K7.Server.Domain.Entities.Devices;
using K7.Server.Domain.Enums;
using K7.Server.Infrastructure.Database.Context.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.UnitTests.Features.Devices;

[TestFixture]
public class DeviceSessionStampTests
{
    private SqliteConnection _connection = null!;
    private ApplicationDbContext _context = null!;

    [SetUp]
    public void SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(_connection)
            .Options;
        _context = new ApplicationDbContext(options);
        _context.Database.EnsureCreated();
    }

    [TearDown]
    public void TearDown()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    [Test]
    public async Task TryBind_ShouldKeepTheFirstDevice_WhenTheAuthorizationIsAlreadyUsed()
    {
        var first = Device("first");
        var second = Device("second");
        _context.Devices.AddRange(first, second);
        await _context.SaveChangesAsync();

        await DeviceSessionStamp.TryBindAsync(_context, first, "auth-1", CancellationToken.None);
        await _context.SaveChangesAsync();
        await DeviceSessionStamp.TryBindAsync(_context, second, "auth-1", CancellationToken.None);

        first.AuthorizationId.Should().Be("auth-1");
        second.AuthorizationId.Should().BeNull();
    }

    [Test]
    public async Task TryBind_ShouldLeaveAnExistingAuthorization_WhenCalledAgain()
    {
        var device = Device("phone");
        device.AuthorizationId = "kept";
        _context.Devices.Add(device);
        await _context.SaveChangesAsync();

        await DeviceSessionStamp.TryBindAsync(_context, device, "other", CancellationToken.None);

        device.AuthorizationId.Should().Be("kept");
    }

    private static Device Device(string name) => new()
    {
        Id = Guid.NewGuid(),
        DeviceName = name,
        ClientType = ClientType.Native,
        LastSeen = DateTimeOffset.UtcNow
    };
}
