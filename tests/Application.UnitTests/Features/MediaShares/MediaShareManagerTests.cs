using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Settings;
using K7.Server.Application.Features.MediaShares.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.UnitTests.Features.MediaShares;

[TestFixture]
public class MediaShareManagerTests
{
    private readonly Dictionary<string, IReadOnlyList<string>> _roles = [];
    private readonly List<Guid> _ids = [];

    private MediaShareTestDatabase _database = null!;
    private IIdentityService _identity = null!;

    [SetUp]
    public void SetUp()
    {
        _roles.Clear();
        _ids.Clear();
        _database = new MediaShareTestDatabase();
        _identity = Substitute.For<IIdentityService>();
        _identity.GetRolesAsync(Arg.Any<string>())
            .Returns(call => [.. _roles.GetValueOrDefault(call.Arg<string>()) ?? []]);
        _identity.GetRolesAsync(Arg.Any<IEnumerable<string>>()).Returns(_roles);

        foreach (var role in new[] { Roles.Administrator, Roles.User, Roles.Guest, null })
        {
            foreach (var enabled in new bool?[] { null, true, false })
                AddUser(role, enabled);
        }

        AddUser(Roles.Administrator, true, u => u.IsActive = false);
        AddUser(Roles.Administrator, true, u => u.DeletedAt = DateTimeOffset.UtcNow);
        AddUser(Roles.Administrator, true, u => u.IdentityUserId = null);
        AddUser(Roles.Administrator, null, u => u.IdentityUserId = null);
        _database.Context.SaveChanges();
        _database.Context.ChangeTracker.Clear();
        _ids.Add(Guid.NewGuid());
    }

    [TearDown]
    public void TearDown() => _database.Dispose();

    [Test]
    public async Task GetUsersWhoCanShare_ShouldAgreeWithTheCheckOfOneAccount()
    {
        var expected = new List<Guid>();
        foreach (var id in _ids)
        {
            if (await Manager().CanUserShareAsync(id))
                expected.Add(id);
        }

        var allowed = await Manager().GetUsersWhoCanShareAsync(_ids);

        expected.Should().NotBeEmpty().And.HaveCountLessThan(_ids.Count);
        allowed.Should().BeEquivalentTo(expected);
    }

    [Test]
    public async Task GetUsersWhoCanShare_ShouldAskForTheRolesOnce_WhateverTheNumberOfAccounts()
    {
        var manager = Manager();

        var first = await manager.GetUsersWhoCanShareAsync(_ids);
        var second = await manager.GetUsersWhoCanShareAsync(_ids);

        second.Should().BeEquivalentTo(first);
        await _identity.Received(1).GetRolesAsync(Arg.Any<IEnumerable<string>>());
        await _identity.DidNotReceive().GetRolesAsync(Arg.Any<string>());
    }

    private MediaShareManager Manager() =>
        new(_database.Context, Substitute.For<IUser>(), _identity, Substitute.For<IServerSettingsService>());

    private void AddUser(string? role, bool? canShare, Action<User>? configure = null)
    {
        var user = new User { Id = Guid.NewGuid(), IdentityUserId = Guid.NewGuid().ToString(), IsActive = true };
        if (role is not null)
            _roles[user.IdentityUserId] = [role];
        configure?.Invoke(user);
        _database.Context.Users.Add(user);
        if (canShare is { } enabled)
        {
            _database.Context.UserCapabilityOverrides.Add(new UserCapabilityOverride
            {
                UserId = user.Id,
                Capability = Capability.CanShareMedia,
                Enabled = enabled
            });
        }

        _ids.Add(user.Id);
    }
}
