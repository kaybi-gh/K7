using K7.Clients.Shared.UI;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Users;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Helpers;

public class SystemUserLabelTests
{
    private IStringLocalizer<SharedResource> _localizer = null!;

    [SetUp]
    public void SetUp()
    {
        _localizer = Substitute.For<IStringLocalizer<SharedResource>>();
        _localizer["Guest"].Returns(new LocalizedString("Guest", "Invite"));
        _localizer["PublicShareUser"].Returns(new LocalizedString("PublicShareUser", "Partage public"));
    }

    [Test]
    public void ForName_ShouldLocalizeGuest_WhenNameIsTheGuestAccount()
    {
        SystemUserLabel.ForName(Roles.Guest, _localizer).Should().Be("Invite");
    }

    [Test]
    public void ForName_ShouldLocalizePublicShare_WhenNameIsTheShareVisitorAccount()
    {
        SystemUserLabel.ForName(SystemUsers.ShareVisitorUserName, _localizer).Should().Be("Partage public");
    }

    [Test]
    public void ForName_ShouldReturnTheName_WhenUserIsRegular()
    {
        SystemUserLabel.ForName("alice", _localizer).Should().Be("alice");
    }

    [Test]
    public void ForName_ShouldReturnNull_WhenNameIsNull()
    {
        SystemUserLabel.ForName(null, _localizer).Should().BeNull();
    }

    [Test]
    public void ForUser_ShouldLocalizeGuest_WhenUserIsGuest()
    {
        SystemUserLabel.ForUser(User(Roles.Guest), _localizer).Should().Be("Invite");
    }

    [Test]
    public void ForUser_ShouldLocalizePublicShare_WhenUserIsShareVisitor()
    {
        SystemUserLabel.ForUser(User(Roles.ShareVisitor), _localizer).Should().Be("Partage public");
    }

    [Test]
    public void ForUser_ShouldReturnNull_WhenUserIsRegular()
    {
        SystemUserLabel.ForUser(User(Roles.User), _localizer).Should().BeNull();
    }

    private static UserDto User(string role) => new()
    {
        Id = Guid.NewGuid(),
        UserName = "name",
        Role = role,
        Created = DateTimeOffset.UtcNow,
        IsActive = true,
        IsGuest = role == Roles.Guest,
        HasPin = false,
        CapabilityOverrides = [],
        LibraryExclusions = [],
        MediaExclusions = []
    };
}
