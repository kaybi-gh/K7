using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Restrictions;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Models;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.UnitTests.Features.Discovery;

[TestFixture]
public class DiscoveryAccessServiceTests
{
    private DiscoveryTestBed _bed = null!;

    [SetUp]
    public void SetUp() => _bed = new DiscoveryTestBed();

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public async Task GetAsync_ShouldAllowEverything_WhenTheServerEnablesItForAUser()
    {
        var access = await _bed.Access.GetAsync();

        access.Watchlist.Should().BeTrue();
        access.Discover.Should().BeTrue();
        access.Requests.Should().BeTrue();
        access.CanBrowse.Should().BeTrue();
        access.IsAdministrator.Should().BeFalse();
        access.AgeGate.Should().BeNull();
    }

    [Test]
    public async Task GetAsync_ShouldFollowEachServerSwitch()
    {
        _bed.Settings = new DiscoverySettingsDto { WatchlistEnabled = false, DiscoverEnabled = false, RequestsEnabled = false };

        var access = await _bed.Access.GetAsync();

        access.Watchlist.Should().BeFalse();
        access.Discover.Should().BeFalse();
        access.Requests.Should().BeFalse();
        access.CanBrowse.Should().BeFalse();
    }

    [Test]
    public async Task GetAsync_ShouldKeepTheWatchlist_WhenOnlyDiscoveryIsOff()
    {
        _bed.Settings = new DiscoverySettingsDto { WatchlistEnabled = true, DiscoverEnabled = false, RequestsEnabled = false };

        var access = await _bed.Access.GetAsync();

        access.Watchlist.Should().BeTrue();
        access.Discover.Should().BeFalse();
        access.CanBrowse.Should().BeTrue();
    }

    [Test]
    public async Task GetAsync_ShouldDenyEverything_WhenTheAccountIsAGuest()
    {
        _bed.SetRole(Roles.Guest);

        var access = await _bed.Access.GetAsync();

        access.Watchlist.Should().BeFalse();
        access.Discover.Should().BeFalse();
        access.Requests.Should().BeFalse();
        access.CanBrowse.Should().BeFalse();
    }

    [Test]
    public async Task GetAsync_ShouldDenyEverything_WhenNobodyIsSignedIn()
    {
        _bed.CurrentUser.Id.Returns((Guid?)null);

        var access = await _bed.Access.GetAsync();

        access.Should().BeSameAs(K7.Server.Application.Features.Discovery.Services.DiscoveryAccess.None);
    }

    [Test]
    public async Task GetAsync_ShouldFlagAdministrators()
    {
        _bed.SetRole(Roles.Administrator);

        var access = await _bed.Access.GetAsync();

        access.IsAdministrator.Should().BeTrue();
        access.Requests.Should().BeTrue();
    }

    [TestCase(Capability.CanDiscover, false, true)]
    [TestCase(Capability.CanRequestMedia, true, false)]
    public async Task GetAsync_ShouldDenyAFeature_WhenItsCapabilityIsTakenFromTheUser(
        Capability capability, bool expectedDiscover, bool expectedRequests)
    {
        _bed.Context.UserCapabilityOverrides.Add(new UserCapabilityOverride
        {
            Id = Guid.NewGuid(),
            UserId = _bed.UserId,
            Capability = capability,
            Enabled = false
        });
        await _bed.SaveAsync();

        var access = await _bed.Access.GetAsync();

        access.Discover.Should().Be(expectedDiscover);
        access.Requests.Should().Be(expectedRequests);
        access.Watchlist.Should().BeTrue();
    }

    [Test]
    public async Task GetAsync_ShouldReturnTheAgeGate_WhenTheUserHasAnAgeRestriction()
    {
        var user = await _bed.Context.Users.FindAsync(_bed.UserId);
        user!.AgeRestrictionEnabled = true;
        user.DateOfBirth = new DateOnly(2014, 1, 1);
        user.HideUnratedTitles = false;
        await _bed.SaveAsync();

        var access = await _bed.Access.GetAsync();

        access.Discover.Should().BeTrue();
        access.AgeGate.Should().NotBeNull();
        access.AgeGate!.DateOfBirth.Should().Be(new DateOnly(2014, 1, 1));
        access.AgeGate.HideUnratedTitles.Should().BeFalse();
    }

    [Test]
    public async Task GetAsync_ShouldKeepTheAccountOut_WhenItIsUnderARestrictionProfile()
    {
        var profile = new ContentRestrictionProfile
        {
            Id = Guid.NewGuid(),
            Name = "Kids",
            RuleFilter = new RuleGroup
            {
                MatchCondition = RuleMatchCondition.Any,
                Items = [new ConditionRuleItem { Field = "Genre", Operator = RuleOperator.Equals, Value = "Horror" }]
            }
        };
        _bed.Context.ContentRestrictionProfiles.Add(profile);
        var user = await _bed.Context.Users.FindAsync(_bed.UserId);
        user!.ContentRestrictionProfileId = profile.Id;
        await _bed.SaveAsync();

        var access = await _bed.Access.GetAsync();

        access.Discover.Should().BeFalse();
        access.Requests.Should().BeFalse();
        access.CanBrowse.Should().BeFalse();
        access.Watchlist.Should().BeTrue("the list itself stays readable, only titles outside the catalog are closed");
    }

    [Test]
    public async Task GetAsync_ShouldNotCountAProfileWithoutRules()
    {
        var profile = new ContentRestrictionProfile { Id = Guid.NewGuid(), Name = "Empty" };
        _bed.Context.ContentRestrictionProfiles.Add(profile);
        var user = await _bed.Context.Users.FindAsync(_bed.UserId);
        user!.ContentRestrictionProfileId = profile.Id;
        await _bed.SaveAsync();

        var access = await _bed.Access.GetAsync();

        access.Discover.Should().BeTrue();
        access.CanBrowse.Should().BeTrue();
    }
}
